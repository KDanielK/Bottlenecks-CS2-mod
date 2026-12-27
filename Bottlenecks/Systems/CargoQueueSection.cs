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
	// Info panel section (Bottlenecks tab) for cargo stations, harbors and cargo airports: where the station's own
	// trucks are driving now, what its truck queue holds and why it waits, and which other companies' trucks are
	// driving to it to collect or deliver goods. It reads only the selected station's own buffers, and only when the
	// panel refreshes while a station is selected (about every 256 frames), never in the background.
	// The UI module renders it under the key "Bottlenecks.Systems.CargoQueueSection" (this type's full name).
	public partial class CargoQueueSection : InfoSectionBase
	{
		// Product lists are sent complete (there are fewer than 64 resources); the UI shows the first rows and
		// expands the rest on click.
		private const int kMaxProducts = 64;

		// One product in the inbound table: trucks coming to collect it, to deliver it, and imports of it, plus who
		// the trucks belong to (index into kSources) for the hover breakdown.
		private sealed class InboundRow
		{
			public Resource Resource;
			public int Collect;
			public int Deliver;
			public int Import;
			public bool InStock;
			public readonly int[] CollectFrom = new int[kSources.Length];
			public readonly int[] DeliverFrom = new int[kSources.Length];
		}

		private struct ProductRow
		{
			public Resource Resource;
			public int Trips;
			public int Exports;
			public bool InStock;
		}

		// Where the station's trucks drive, in display order. "returning" only applies to trucks on the road.
		private static readonly string[] kDestinations = { "warehouses", "exports", "stations", "companies", "mail", "other", "returning" };
		private const int kWarehouses = 0, kExports = 1, kStations = 2, kCompanies = 3, kMail = 4, kOther = 5, kReturning = 6;
		private const int kQueueDestinations = kReturning;

		// Who an inbound truck belongs to: same classification as kDestinations, applied to the truck's owner
		// ("imports" = outside connections, "mail" = post facilities).
		private static readonly string[] kSources = { "warehouses", "imports", "stations", "companies", "mail", "other" };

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
		// Other companies' trucks driving to this station: to collect goods (buyers) or to deliver goods.
		private const int kMaxInboundProducts = 64;
		private int m_Collecting;
		private int m_Delivering;
		private readonly List<InboundRow> m_InboundProducts = new List<InboundRow>();
		private int m_OtherInboundProducts;

		protected override string group => nameof(CargoQueueSection);

		[Preserve]
		protected override void OnCreate()
		{
			base.OnCreate();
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
			m_Collecting = 0;
			m_Delivering = 0;
			m_InboundProducts.Clear();
			m_OtherInboundProducts = 0;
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
			CountInbound(station);

			// Stock is read now: the panel writes the properties later, when the buffer may no longer be valid.
			for (int i = 0; i < m_Products.Count; i++)
			{
				ProductRow row = m_Products[i];
				row.InStock = InStock(station, row.Resource);
				m_Products[i] = row;
			}

			for (int i = 0; i < m_InboundProducts.Count; i++)
			{
				m_InboundProducts[i].InStock = InStock(station, m_InboundProducts[i].Resource);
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

				Resource cargo = TruckCargo(vehicle, truck);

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

		// Trucks of other companies driving to this station. The game lists every delivery truck in its target's
		// GuestVehicle buffer from creation until it delivers, so this reads only the station's own list.
		// Buyers collecting goods have the Buying flag; all others bring goods in.
		private void CountInbound(Entity station)
		{
			if (!EntityManager.TryGetBuffer(station, true, out DynamicBuffer<Game.Vehicles.GuestVehicle> guests))
			{
				return;
			}

			Dictionary<Resource, InboundRow> products = new Dictionary<Resource, InboundRow>();
			for (int i = 0; i < guests.Length; i++)
			{
				Entity vehicle = guests[i].m_Vehicle;
				if (!EntityManager.TryGetComponent(vehicle, out Game.Vehicles.DeliveryTruck truck) ||
					(truck.m_State & Game.Vehicles.DeliveryTruckFlags.Returning) != 0 ||
					!EntityManager.TryGetComponent(vehicle, out Target target) || target.m_Target != station)
				{
					continue;
				}

				Entity owner = EntityManager.TryGetComponent(vehicle, out Owner o) ? o.m_Owner : Entity.Null;
				if (owner == station)
				{
					continue;
				}

				Resource cargo = TruckCargo(vehicle, truck);
				bool collecting = (truck.m_State & Game.Vehicles.DeliveryTruckFlags.Buying) != 0;
				if (collecting)
				{
					m_Collecting++;
				}
				else
				{
					m_Delivering++;
				}

				int source = Destination(owner, false, false);
				if (source == kOther && owner != Entity.Null && EntityManager.HasComponent<Game.Buildings.PostFacility>(owner))
				{
					source = kMail;
				}

				// Mail counts as products too (Local, Unsorted and Outgoing Mail), so it shows in the table.
				for (int bit = 0; bit < 64; bit++)
				{
					Resource resource = (Resource)(1UL << bit);
					if ((cargo & resource) == Resource.NoResource)
					{
						continue;
					}

					if (!products.TryGetValue(resource, out InboundRow row))
					{
						row = new InboundRow { Resource = resource };
						products[resource] = row;
					}

					if (collecting)
					{
						row.Collect++;
						row.CollectFrom[source]++;
					}
					else if (source == kExports)
					{
						row.Import++;
					}
					else
					{
						row.Deliver++;
						row.DeliverFrom[source]++;
					}
				}
			}

			List<InboundRow> sorted = new List<InboundRow>(products.Values);
			sorted.Sort((a, b) => (b.Collect + b.Deliver + b.Import).CompareTo(a.Collect + a.Deliver + a.Import));
			for (int i = 0; i < sorted.Count && i < kMaxInboundProducts; i++)
			{
				m_InboundProducts.Add(sorted[i]);
			}

			m_OtherInboundProducts = math.max(0, sorted.Count - kMaxInboundProducts);
		}

		// Cargo can sit on the trailers: combine the whole truck.
		private Resource TruckCargo(Entity vehicle, Game.Vehicles.DeliveryTruck truck)
		{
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

			return cargo;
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

			writer.PropertyName("collecting");
			writer.Write(m_Collecting);
			writer.PropertyName("delivering");
			writer.Write(m_Delivering);
			writer.PropertyName("inboundProducts");
			writer.ArrayBegin(m_InboundProducts.Count);
			for (int i = 0; i < m_InboundProducts.Count; i++)
			{
				writer.TypeBegin("Bottlenecks.CargoQueueInboundProduct");
				writer.PropertyName("resource");
				writer.Write(Enum.GetName(typeof(Resource), m_InboundProducts[i].Resource));
				writer.PropertyName("collect");
				writer.Write(m_InboundProducts[i].Collect);
				writer.PropertyName("deliver");
				writer.Write(m_InboundProducts[i].Deliver);
				writer.PropertyName("import");
				writer.Write(m_InboundProducts[i].Import);
				writer.PropertyName("inStock");
				writer.Write(m_InboundProducts[i].InStock);
				writer.PropertyName("collectFrom");
				WriteSources(writer, m_InboundProducts[i].CollectFrom);
				writer.PropertyName("deliverFrom");
				WriteSources(writer, m_InboundProducts[i].DeliverFrom);
				writer.TypeEnd();
			}

			writer.ArrayEnd();
			writer.PropertyName("otherInboundProducts");
			writer.Write(m_OtherInboundProducts);
		}

		// Who the trucks belong to, only the non-zero kinds (for the hover breakdown in the inbound table).
		private static void WriteSources(IJsonWriter writer, int[] counts)
		{
			int length = 0;
			for (int i = 0; i < counts.Length; i++)
			{
				length += counts[i] > 0 ? 1 : 0;
			}

			writer.ArrayBegin(length);
			for (int i = 0; i < counts.Length; i++)
			{
				if (counts[i] == 0)
				{
					continue;
				}

				writer.TypeBegin("Bottlenecks.CargoQueueDestination");
				writer.PropertyName("kind");
				writer.Write(kSources[i]);
				writer.PropertyName("trips");
				writer.Write(counts[i]);
				writer.TypeEnd();
			}

			writer.ArrayEnd();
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
