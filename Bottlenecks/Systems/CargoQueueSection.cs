using System;
using System.Collections.Generic;
using Colossal.Entities;
using Colossal.UI.Binding;
using Game.Citizens;
using Game.Common;
using Game.Companies;
using Game.Economy;
using Game.Prefabs;
using Game.Simulation;
using Game.Tools;
using Game.UI.InGame;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.Scripting;

namespace Bottlenecks.Systems
{
	// Info panel section for cargo stations, harbors and cargo airports: where the station's trucks on the road
	// are driving now, what its truck queue holds (by destination and product), and which companies are waiting
	// to buy from it. Computed only when the
	// panel refreshes while a station is selected (about every 256 frames), never in the background.
	// The UI module renders it under the key "Bottlenecks.Systems.CargoQueueSection" (this type's full name).
	public partial class CargoQueueSection : InfoSectionBase
	{
		private const int kMaxProducts = 8;

		private struct ProductRow
		{
			public Resource Resource;
			public int Trips;
			public int Exports;
			public bool InStock;
		}

		private struct BuyerRow
		{
			public Resource Resource;
			public int Buyers;
			public bool InStock;
			public bool Stored;
		}

		// Where the station's trucks drive, in display order. "returning" only applies to trucks on the road.
		private static readonly string[] kDestinations = { "warehouses", "exports", "stations", "companies", "mail", "other", "returning" };
		private const int kWarehouses = 0, kExports = 1, kStations = 2, kCompanies = 3, kMail = 4, kOther = 5, kReturning = 6;
		private const int kQueueDestinations = kReturning;

		private EntityQuery m_CompanyTripQuery;

		private int m_Queued;
		private int m_Trucks;
		private int m_Available;
		private int m_InUse;
		private float m_Efficiency;

		// What lowers the efficiency that limits the vehicles, worst first (as the game's efficiency section shows it).
		private const int kMaxEfficiencyFactors = 3;
		private readonly List<Game.Buildings.Efficiency> m_EfficiencyFactors = new List<Game.Buildings.Efficiency>();
		private int m_OnRoad;
		private readonly int[] m_RoadDestinations = new int[kDestinations.Length];
		private readonly List<ProductRow> m_RoadProducts = new List<ProductRow>();
		private int m_OtherRoadProducts;
		private readonly int[] m_DestinationTrips = new int[kDestinations.Length];
		private readonly List<ProductRow> m_Products = new List<ProductRow>();
		private int m_OtherProducts;
		private readonly List<BuyerRow> m_Buyers = new List<BuyerRow>();
		private int m_BuyerTotal;
		private int m_OtherBuyerProducts;

		protected override string group => nameof(CargoQueueSection);

		[Preserve]
		protected override void OnCreate()
		{
			base.OnCreate();
			m_CompanyTripQuery = GetEntityQuery(
				ComponentType.ReadOnly<CompanyData>(),
				ComponentType.ReadOnly<TripNeeded>(),
				ComponentType.Exclude<Deleted>(),
				ComponentType.Exclude<Temp>());
			m_InfoUISystem.AddMiddleSection(this);
		}

		protected override void Reset()
		{
			m_Queued = 0;
			m_Trucks = 0;
			m_Available = 0;
			m_InUse = 0;
			m_Efficiency = 1f;
			m_EfficiencyFactors.Clear();
			m_OnRoad = 0;
			Array.Clear(m_RoadDestinations, 0, m_RoadDestinations.Length);
			m_RoadProducts.Clear();
			m_OtherRoadProducts = 0;
			Array.Clear(m_DestinationTrips, 0, m_DestinationTrips.Length);
			m_Products.Clear();
			m_OtherProducts = 0;
			m_Buyers.Clear();
			m_BuyerTotal = 0;
			m_OtherBuyerProducts = 0;
		}

		[Preserve]
		protected override void OnUpdate()
		{
			Entity entity = selectedEntity;
			visible = Mod.Settings != null && Mod.Settings.ShowCargoQueueDetails &&
				EntityManager.HasComponent<Game.Buildings.CargoTransportStation>(entity) &&
				EntityManager.HasComponent<Game.Companies.StorageCompany>(entity) &&
				EntityManager.HasBuffer<TripNeeded>(entity);
		}

		protected override void OnProcess()
		{
			Entity station = selectedEntity;
			Resource stored = TryGetComponentWithUpgrades<StorageCompanyData>(station, selectedPrefab, out StorageCompanyData storage) ? storage.m_StoredResources : Resource.NoResource;
			// Same rule as the game (TripNeededSystem / VehicleUtils.GetTransportCompanyAvailableVehicles): the station
			// sends a truck only while it owns fewer vehicles than are available, and efficiency (excluding lack of
			// resources) scales the available vehicles down. At 0 available the game clears the queue.
			if (TryGetComponentWithUpgrades(station, selectedPrefab, out TransportCompanyData transportCompany))
			{
				m_Trucks = transportCompany.m_MaxTransports;
			}

			if (EntityManager.TryGetBuffer(station, true, out DynamicBuffer<Game.Buildings.Efficiency> efficiency))
			{
				m_Efficiency = math.min(Game.Buildings.BuildingUtils.GetEfficiencyExcludingFactor(efficiency, Game.Buildings.EfficiencyFactor.LackResources), 1f);
				for (int i = 0; i < efficiency.Length; i++)
				{
					if (efficiency[i].m_Factor != Game.Buildings.EfficiencyFactor.LackResources && efficiency[i].m_Efficiency < 0.995f)
					{
						m_EfficiencyFactors.Add(efficiency[i]);
					}
				}

				m_EfficiencyFactors.Sort((a, b) => a.m_Efficiency.CompareTo(b.m_Efficiency));
				if (m_EfficiencyFactors.Count > kMaxEfficiencyFactors)
				{
					m_EfficiencyFactors.RemoveRange(kMaxEfficiencyFactors, m_EfficiencyFactors.Count - kMaxEfficiencyFactors);
				}
			}

			m_Available = Game.Buildings.BuildingUtils.GetVehicleCapacity(m_Efficiency, m_Trucks);

			CountRoad(station);
			CountQueue(station);
			CountBuyers(station);

			// Stock is read now: the panel writes the properties later, when the buffer may no longer be valid.
			for (int i = 0; i < m_Products.Count; i++)
			{
				ProductRow row = m_Products[i];
				row.InStock = InStock(station, row.Resource);
				m_Products[i] = row;
			}

			for (int i = 0; i < m_Buyers.Count; i++)
			{
				BuyerRow row = m_Buyers[i];
				row.InStock = InStock(station, row.Resource);
				row.Stored = (stored & row.Resource) != Resource.NoResource;
				m_Buyers[i] = row;
			}
		}

		private void CountQueue(Entity station)
		{
			Dictionary<Resource, ProductRow> products = new Dictionary<Resource, ProductRow>();
			DynamicBuffer<TripNeeded> trips = EntityManager.GetBuffer<TripNeeded>(station, true);
			m_Queued = trips.Length;
			for (int i = 0; i < trips.Length; i++)
			{
				TripNeeded trip = trips[i];
				bool mail = IsMail(trip.m_Resource) || trip.m_Purpose == Purpose.ReturnUnsortedMail || trip.m_Purpose == Purpose.ReturnLocalMail || trip.m_Purpose == Purpose.ReturnOutgoingMail;
				int destination = Destination(trip.m_TargetAgent, mail, trip.m_Purpose == Purpose.Exporting);
				m_DestinationTrips[destination]++;
				AddProduct(products, trip.m_Resource, destination);
			}

			m_OtherProducts = TopProducts(products, m_Products);
		}

		// The station's own trucks that are driving right now (a truck's trip leaves the queue when it departs).
		private void CountRoad(Entity station)
		{
			if (!EntityManager.TryGetBuffer(station, true, out DynamicBuffer<Game.Vehicles.OwnedVehicle> vehicles))
			{
				return;
			}

			m_InUse = vehicles.Length;
			Dictionary<Resource, ProductRow> products = new Dictionary<Resource, ProductRow>();
			for (int i = 0; i < vehicles.Length; i++)
			{
				Entity vehicle = vehicles[i].m_Vehicle;
				if (!EntityManager.TryGetComponent(vehicle, out Game.Vehicles.DeliveryTruck truck) ||
					EntityManager.HasComponent<Game.Vehicles.ParkedCar>(vehicle))
				{
					continue;
				}

				// Cargo can sit on the trailers: combine the whole truck.
				Resource cargo = truck.m_Resource;
				if (EntityManager.TryGetBuffer(vehicle, true, out DynamicBuffer<Game.Vehicles.LayoutElement> layout))
				{
					for (int l = 0; l < layout.Length; l++)
					{
						if (EntityManager.TryGetComponent(layout[l].m_Vehicle, out Game.Vehicles.DeliveryTruck part))
						{
							cargo |= part.m_Resource;
						}
					}
				}

				m_OnRoad++;
				int destination;
				if ((truck.m_State & Game.Vehicles.DeliveryTruckFlags.Returning) != 0)
				{
					destination = kReturning;
				}
				else
				{
					Entity target = EntityManager.TryGetComponent(vehicle, out Target t) ? t.m_Target : Entity.Null;
					destination = Destination(target, IsMail(cargo), false);
				}

				m_RoadDestinations[destination]++;
				if (destination != kReturning)
				{
					AddProduct(products, cargo, destination);
				}
			}

			m_OtherRoadProducts = TopProducts(products, m_RoadProducts);
		}

		// Counts one trip or truck per product it carries (mail is shown as a destination, not a product).
		private static void AddProduct(Dictionary<Resource, ProductRow> products, Resource cargo, int destination)
		{
			if (destination == kMail)
			{
				return;
			}

			for (int bit = 0; bit < 64; bit++)
			{
				Resource resource = (Resource)(1UL << bit);
				if ((cargo & resource) == Resource.NoResource)
				{
					continue;
				}

				products.TryGetValue(resource, out ProductRow row);
				row.Resource = resource;
				row.Trips++;
				if (destination == kExports)
				{
					row.Exports++;
				}

				products[resource] = row;
			}
		}

		// Fills the top products by count and returns how many other products there are.
		private static int TopProducts(Dictionary<Resource, ProductRow> products, List<ProductRow> top)
		{
			List<ProductRow> sorted = new List<ProductRow>(products.Values);
			sorted.Sort((a, b) => b.Trips.CompareTo(a.Trips));
			for (int i = 0; i < sorted.Count && i < kMaxProducts; i++)
			{
				top.Add(sorted[i]);
			}

			return math.max(0, sorted.Count - kMaxProducts);
		}

		// Index into kDestinations. The target is a company (queued trips) or a building (trucks on the road);
		// a building is resolved to the company renting it.
		private int Destination(Entity target, bool mail, bool exporting)
		{
			if (mail)
			{
				return kMail;
			}

			bool exists = target != Entity.Null && EntityManager.Exists(target);
			if (exporting || (exists && EntityManager.HasComponent<Game.Objects.OutsideConnection>(target)))
			{
				return kExports;
			}

			if (!exists)
			{
				return kOther;
			}

			if (EntityManager.HasComponent<Game.Buildings.CargoTransportStation>(target))
			{
				return kStations;
			}

			if (!EntityManager.HasComponent<CompanyData>(target) &&
				EntityManager.TryGetBuffer(target, true, out DynamicBuffer<Game.Buildings.Renter> renters))
			{
				for (int i = 0; i < renters.Length; i++)
				{
					if (EntityManager.HasComponent<CompanyData>(renters[i].m_Renter))
					{
						target = renters[i].m_Renter;
						break;
					}
				}
			}

			if (EntityManager.HasComponent<Game.Companies.StorageCompany>(target))
			{
				return kWarehouses;
			}

			return EntityManager.HasComponent<CompanyData>(target) ? kCompanies : kOther;
		}

		// A company buying from the station sends its own truck: the trip waits in the buyer's queue, not the station's.
		private void CountBuyers(Entity station)
		{
			Dictionary<Resource, int> bought = new Dictionary<Resource, int>();
			NativeArray<Entity> companies = m_CompanyTripQuery.ToEntityArray(Allocator.Temp);
			try
			{
				for (int i = 0; i < companies.Length; i++)
				{
					DynamicBuffer<TripNeeded> trips = EntityManager.GetBuffer<TripNeeded>(companies[i], true);
					for (int t = 0; t < trips.Length; t++)
					{
						if (trips[t].m_TargetAgent != station || (trips[t].m_Purpose != Purpose.CompanyShopping && trips[t].m_Purpose != Purpose.Shopping))
						{
							continue;
						}

						bought.TryGetValue(trips[t].m_Resource, out int count);
						bought[trips[t].m_Resource] = count + 1;
						m_BuyerTotal++;
					}
				}
			}
			finally
			{
				companies.Dispose();
			}

			List<BuyerRow> sorted = new List<BuyerRow>();
			foreach (KeyValuePair<Resource, int> kv in bought)
			{
				sorted.Add(new BuyerRow { Resource = kv.Key, Buyers = kv.Value });
			}

			sorted.Sort((a, b) => b.Buyers.CompareTo(a.Buyers));
			for (int i = 0; i < sorted.Count; i++)
			{
				if (i < kMaxProducts)
				{
					m_Buyers.Add(sorted[i]);
				}
				else
				{
					m_OtherBuyerProducts++;
				}
			}
		}

		private static bool IsMail(Resource resource)
		{
			return (resource & (Resource.UnsortedMail | Resource.LocalMail | Resource.OutgoingMail)) != Resource.NoResource;
		}

		private bool InStock(Entity station, Resource resource)
		{
			return EntityManager.HasBuffer<Game.Economy.Resources>(station) &&
				EconomyUtils.GetResources(resource, EntityManager.GetBuffer<Game.Economy.Resources>(station, true)) > 0;
		}

		public override void OnWriteProperties(IJsonWriter writer)
		{
			writer.PropertyName("queued");
			writer.Write(m_Queued);
			writer.PropertyName("trucks");
			writer.Write(m_Trucks);
			writer.PropertyName("available");
			writer.Write(m_Available);
			writer.PropertyName("inUse");
			writer.Write(m_InUse);
			writer.PropertyName("efficiency");
			writer.Write((int)math.round(m_Efficiency * 100f));
			// Factor names use the game's own locale key SelectedInfoPanel.EFFICIENCY_FACTORS[<name>].
			writer.PropertyName("efficiencyFactors");
			writer.ArrayBegin(m_EfficiencyFactors.Count);
			for (int i = 0; i < m_EfficiencyFactors.Count; i++)
			{
				float value = math.max(0f, m_EfficiencyFactors[i].m_Efficiency);
				writer.TypeBegin("Bottlenecks.CargoQueueEfficiencyFactor");
				writer.PropertyName("factor");
				writer.Write(Enum.GetName(typeof(Game.Buildings.EfficiencyFactor), m_EfficiencyFactors[i].m_Factor));
				writer.PropertyName("value");
				writer.Write(value <= 0f ? -100 : math.max(-99, (int)math.round(100f * value) - 100));
				writer.TypeEnd();
			}

			writer.ArrayEnd();
			writer.PropertyName("dispatch");
			writer.Write(m_Queued == 0 ? "idle" : m_Available == 0 ? "stopped" : m_InUse >= m_Available ? "limit" : "sending");
			writer.PropertyName("tripsPerTruck");
			writer.Write(m_Queued / math.max(1, m_Available));
			writer.PropertyName("notSelling");
			writer.Write(m_Queued >= ResourcePathfindSetup.kCargoStationMaxTripNeededQueue);
			writer.PropertyName("sellingLimit");
			writer.Write(ResourcePathfindSetup.kCargoStationMaxTripNeededQueue);

			// Every destination is always listed: 0% is a signal too (e.g. no trucks between stations).
			writer.PropertyName("destinations");
			WriteDestinations(writer, m_DestinationTrips, kQueueDestinations);
			writer.PropertyName("products");
			WriteProducts(writer, m_Products);
			writer.PropertyName("otherProducts");
			writer.Write(m_OtherProducts);

			writer.PropertyName("onRoad");
			writer.Write(m_OnRoad);
			writer.PropertyName("roadDestinations");
			WriteDestinations(writer, m_RoadDestinations, kDestinations.Length);
			writer.PropertyName("roadProducts");
			WriteProducts(writer, m_RoadProducts);
			writer.PropertyName("otherRoadProducts");
			writer.Write(m_OtherRoadProducts);

			writer.PropertyName("buyers");
			writer.Write(m_BuyerTotal);
			writer.PropertyName("buyerProducts");
			writer.ArrayBegin(m_Buyers.Count);
			for (int i = 0; i < m_Buyers.Count; i++)
			{
				writer.TypeBegin("Bottlenecks.CargoQueueBuyer");
				writer.PropertyName("resource");
				writer.Write(Enum.GetName(typeof(Resource), m_Buyers[i].Resource));
				writer.PropertyName("buyers");
				writer.Write(m_Buyers[i].Buyers);
				writer.PropertyName("inStock");
				writer.Write(m_Buyers[i].InStock);
				writer.PropertyName("stored");
				writer.Write(m_Buyers[i].Stored);
				writer.TypeEnd();
			}

			writer.ArrayEnd();
			writer.PropertyName("otherBuyerProducts");
			writer.Write(m_OtherBuyerProducts);
		}

		private static void WriteDestinations(IJsonWriter writer, int[] counts, int length)
		{
			writer.ArrayBegin(length);
			for (int i = 0; i < length; i++)
			{
				writer.TypeBegin("Bottlenecks.CargoQueueDestination");
				writer.PropertyName("kind");
				writer.Write(kDestinations[i]);
				writer.PropertyName("trips");
				writer.Write(counts[i]);
				writer.TypeEnd();
			}

			writer.ArrayEnd();
		}

		private static void WriteProducts(IJsonWriter writer, List<ProductRow> products)
		{
			writer.ArrayBegin(products.Count);
			for (int i = 0; i < products.Count; i++)
			{
				writer.TypeBegin("Bottlenecks.CargoQueueProduct");
				writer.PropertyName("resource");
				writer.Write(Enum.GetName(typeof(Resource), products[i].Resource));
				writer.PropertyName("trips");
				writer.Write(products[i].Trips);
				writer.PropertyName("exports");
				writer.Write(products[i].Exports);
				writer.PropertyName("inStock");
				writer.Write(products[i].InStock);
				writer.TypeEnd();
			}

			writer.ArrayEnd();
		}
	}
}
