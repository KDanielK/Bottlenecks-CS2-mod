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
	// Info panel section for cargo stations, harbors and cargo airports: what the station's truck queue holds
	// (by destination and product) and which companies are waiting to buy from it. Computed only when the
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

		// Where the station's trucks drive. Order = display order when counts are equal.
		private static readonly string[] kDestinations = { "warehouses", "exports", "stations", "companies", "mail", "other" };

		private EntityQuery m_CompanyTripQuery;

		private int m_Queued;
		private int m_Trucks;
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
			if (EntityManager.TryGetComponent(selectedPrefab, out TransportCompanyData transportCompany))
			{
				m_Trucks = transportCompany.m_MaxTransports;
			}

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
				int destination = Destination(trips[i]);
				m_DestinationTrips[destination]++;
				if (kDestinations[destination] == "mail" || trips[i].m_Resource == Resource.NoResource)
				{
					continue;
				}

				products.TryGetValue(trips[i].m_Resource, out ProductRow row);
				row.Resource = trips[i].m_Resource;
				row.Trips++;
				if (kDestinations[destination] == "exports")
				{
					row.Exports++;
				}

				products[trips[i].m_Resource] = row;
			}

			List<ProductRow> sorted = new List<ProductRow>(products.Values);
			sorted.Sort((a, b) => b.Trips.CompareTo(a.Trips));
			for (int i = 0; i < sorted.Count; i++)
			{
				if (i < kMaxProducts)
				{
					m_Products.Add(sorted[i]);
				}
				else
				{
					m_OtherProducts++;
				}
			}
		}

		// Index into kDestinations: where this trip's truck drives.
		private int Destination(TripNeeded trip)
		{
			if (IsMail(trip.m_Resource) || trip.m_Purpose == Purpose.ReturnUnsortedMail || trip.m_Purpose == Purpose.ReturnLocalMail || trip.m_Purpose == Purpose.ReturnOutgoingMail)
			{
				return 4;
			}

			Entity target = trip.m_TargetAgent;
			bool exists = target != Entity.Null && EntityManager.Exists(target);
			if (trip.m_Purpose == Purpose.Exporting || (exists && EntityManager.HasComponent<Game.Objects.OutsideConnection>(target)))
			{
				return 1;
			}

			if (!exists)
			{
				return 5;
			}

			if (EntityManager.HasComponent<Game.Buildings.CargoTransportStation>(target))
			{
				return 2;
			}

			if (EntityManager.HasComponent<Game.Companies.StorageCompany>(target))
			{
				return 0;
			}

			return EntityManager.HasComponent<CompanyData>(target) ? 3 : 5;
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
			writer.PropertyName("tripsPerTruck");
			writer.Write(m_Queued / math.max(1, m_Trucks));
			writer.PropertyName("notSelling");
			writer.Write(m_Queued >= ResourcePathfindSetup.kCargoStationMaxTripNeededQueue);
			writer.PropertyName("sellingLimit");
			writer.Write(ResourcePathfindSetup.kCargoStationMaxTripNeededQueue);

			int destinations = 0;
			for (int i = 0; i < kDestinations.Length; i++)
			{
				destinations += m_DestinationTrips[i] > 0 ? 1 : 0;
			}

			writer.PropertyName("destinations");
			writer.ArrayBegin(destinations);
			for (int i = 0; i < kDestinations.Length; i++)
			{
				if (m_DestinationTrips[i] == 0)
				{
					continue;
				}

				writer.TypeBegin("Bottlenecks.CargoQueueDestination");
				writer.PropertyName("kind");
				writer.Write(kDestinations[i]);
				writer.PropertyName("trips");
				writer.Write(m_DestinationTrips[i]);
				writer.TypeEnd();
			}

			writer.ArrayEnd();

			writer.PropertyName("products");
			writer.ArrayBegin(m_Products.Count);
			for (int i = 0; i < m_Products.Count; i++)
			{
				writer.TypeBegin("Bottlenecks.CargoQueueProduct");
				writer.PropertyName("resource");
				writer.Write(Enum.GetName(typeof(Resource), m_Products[i].Resource));
				writer.PropertyName("trips");
				writer.Write(m_Products[i].Trips);
				writer.PropertyName("exports");
				writer.Write(m_Products[i].Exports);
				writer.PropertyName("inStock");
				writer.Write(m_Products[i].InStock);
				writer.TypeEnd();
			}

			writer.ArrayEnd();
			writer.PropertyName("otherProducts");
			writer.Write(m_OtherProducts);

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
	}
}
