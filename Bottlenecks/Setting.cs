using System.Collections.Generic;
using Colossal;
using Colossal.IO.AssetDatabase;
using Game.Modding;
using Game.Settings;

namespace Bottlenecks
{
    [FileLocation(nameof(Bottlenecks))]
    [SettingsUIGroupOrder(kGroup, kCargoGroup)]
    [SettingsUIShowGroupName(kGroup, kCargoGroup)]
    public class Setting : ModSetting
    {
        public const string kSection = "Main";
        public const string kGroup = "Deadlocks";
        public const string kCargoGroup = "CargoStations";

        public Setting(IMod mod)
            : base(mod)
        {
        }

        [SettingsUISection(kSection, kGroup)]
        public bool HoldDeadlockedTrains { get; set; } = true;

        [SettingsUISection(kSection, kGroup)]
        public bool PauseOnDeadlock { get; set; } = false;

        [SettingsUISection(kSection, kGroup)]
        public bool ShowNotifications { get; set; } = true;

        [SettingsUISection(kSection, kCargoGroup)]
        public bool ShowCargoStationIcons { get; set; } = true;

        [SettingsUISection(kSection, kCargoGroup)]
        public bool ShowCargoQueueDetails { get; set; } = true;

        [SettingsUISection(kSection, kCargoGroup)]
        public bool BulkFreightOptimisation { get; set; } = false;

        // Recover from a cargo backlog: write-only button property, not saved.
        [SettingsUISection(kSection, kCargoGroup)]
        [SettingsUIButton]
        [SettingsUIConfirmation(null, null)]
        public bool ResetCargoTransfers
        {
            set { Systems.CargoQueueTestSystem.RequestReset(); }
        }

        public override void SetDefaults()
        {
            HoldDeadlockedTrains = true;
            PauseOnDeadlock = false;
            ShowNotifications = true;
            ShowCargoStationIcons = true;
            ShowCargoQueueDetails = true;
            BulkFreightOptimisation = false;
        }
    }

    public class LocaleEN : IDictionarySource
    {
        private readonly Setting m_Setting;

        public LocaleEN(Setting setting)
        {
            m_Setting = setting;
        }

        public IEnumerable<KeyValuePair<string, string>> ReadEntries(IList<IDictionaryEntryError> errors, Dictionary<string, int> indexCounts)
        {
            return new Dictionary<string, string>
            {
                { m_Setting.GetSettingsLocaleID(), "Bottlenecks" },
                { m_Setting.GetOptionTabLocaleID(Setting.kSection), "Main" },
                { m_Setting.GetOptionGroupLocaleID(Setting.kGroup), "Deadlocks" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.HoldDeadlockedTrains)), "Hold deadlocked trains" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.HoldDeadlockedTrains)), "Keep trains that are stuck in a deadlock on the track (frozen with a red icon) instead of letting the game despawn them, so you can see and fix the rail layout. Remove them yourself or fix the layout to free them." },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.PauseOnDeadlock)), "Pause on deadlock" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.PauseOnDeadlock)), "Pause the game when a new train deadlock is detected." },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ShowNotifications)), "Show notifications" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ShowNotifications)), "Show a notification card when a train deadlock is detected. Click it to move the camera there." },

                { m_Setting.GetOptionGroupLocaleID(Setting.kCargoGroup), "Cargo stations" },
                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ShowCargoStationIcons)), "Show cargo station icons" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ShowCargoStationIcons)), "Show an icon on cargo stations, harbors and cargo airports whose truck queue is too long: blue when it has stopped selling to companies for a while, orange when it is falling behind, red when it has a runaway backlog." },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ShowCargoQueueDetails)), "Show truck queue details" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ShowCargoQueueDetails)), "Adds a Bottlenecks tab to the info panel of cargo stations, harbors and cargo airports: where the station's vehicles in use are driving now, where its queued truck trips go next (warehouses, exports, other stations, mail), which products they carry, and which other trucks are driving to the station to collect or deliver goods, with the products that are out of stock." },
                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.BulkFreightOptimisation)), "Bulk freight optimisation" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.BulkFreightOptimisation)), "Frees up the trucks at your cargo stations, harbors and cargo airports. These stations pass large amounts of bulk cargo to each other, and the game often sends it by truck, even between stations that one of your cargo lines connects. Their trucks then spend their time driving goods alongside your tracks and shipping lanes, and the truck queues grow. With this on, cargo between two stations goes by the cargo line that connects them (train, ship or airplane). The trucks are then free for the trips only they can make: to and from companies, warehouses and container yards. Shorter truck queues help stations keep selling to companies and keep mail moving. Applies to newly planned transfers; 'Reset cargo transfers' re-plans an existing backlog right away. Make sure busy lines have enough vehicles." },
                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ResetCargoTransfers)), "Reset cargo transfers" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ResetCargoTransfers)), "Clears the queued truck trips at all cargo stations, harbors and cargo airports, and the pending transfer requests at all storage buildings, so a backlog (for example after a traffic jam) does not block your supply chain and mail. Storage buildings then plan new transfers from their actual stock. Goods in queued trips are lost; vehicles already on the road continue. Save first." },
                { "Bottlenecks.BulkFreightTip.Title", "Cargo transfers reset" },
                { "Bottlenecks.BulkFreightTip.Message", "Your stations are now planning their transfers again. Bulk freight optimisation is off, so much of the cargo between your cargo stations, harbors and cargo airports will go by truck again, even where a cargo line connects them. Turn it on to send that cargo by train, ship or airplane instead. This frees up the stations' trucks for companies, warehouses and container yards, and helps keep a new backlog from building up. You can change it later under Options > Bottlenecks." },
                { "Bottlenecks.BulkFreightTip.TurnOn", "Turn it on" },
                { "Bottlenecks.BulkFreightTip.NotNow", "Not now" },
                { m_Setting.GetOptionWarningLocaleID(nameof(Setting.ResetCargoTransfers)), "Reset all cargo transfers? Queued truck trips and pending transfer requests are cleared, and goods in queued trips are lost. Make sure you have a backup save." },

                { "Bottlenecks.CargoQueue.TITLE", "Station truck queue" },
                { "Bottlenecks.CargoQueue.TITLE_TOOLTIP", "Trips waiting for one of this station's own vehicles, served in order. A trip leaves the queue when its vehicle departs and then shows under 'Station vehicles in use'. Vehicles that other companies send to collect goods here are not in this queue; see 'Inbound trucks'." },
                { "Bottlenecks.CargoQueue.QUEUED", "Queued trips" },
                { "Bottlenecks.CargoQueue.PER_TRUCK", "{COUNT} per available vehicle" },
                { "Bottlenecks.CargoQueue.NOT_SELLING", "Not selling: {LIMIT} or more trips queued, so companies buy elsewhere" },
                { "Bottlenecks.CargoQueue.EMPTY", "No trips waiting: the trucks are keeping up" },
                { "Bottlenecks.CargoQueue.DESTINATIONS", "Waiting trips go to" },
                { "Bottlenecks.CargoQueue.DEST_warehouses", "Warehouses" },
                { "Bottlenecks.CargoQueue.DEST_exports", "Exports (outside connections)" },
                { "Bottlenecks.CargoQueue.DEST_stations", "Other cargo stations" },
                { "Bottlenecks.CargoQueue.DEST_companies", "Companies" },
                { "Bottlenecks.CargoQueue.DEST_mail", "Mail" },
                { "Bottlenecks.CargoQueue.DEST_other", "Other" },
                { "Bottlenecks.CargoQueue.DEST_warehouses_TOOLTIP", "Warehouses: storage companies that are not a cargo station, harbor or cargo airport." },
                { "Bottlenecks.CargoQueue.DEST_exports_TOOLTIP", "Goods sold out of the city, or trips to an outside connection (road, rail, harbor or airport)." },
                { "Bottlenecks.CargoQueue.DEST_stations_TOOLTIP", "Other cargo stations, harbors and cargo airports, by road. With bulk freight optimisation on, cargo between two stations that a cargo line connects goes by that line instead, so what is left here is mostly to stations no cargo line connects." },
                { "Bottlenecks.CargoQueue.DEST_companies_TOOLTIP", "Companies that are not warehouses: industry, commercial and offices." },
                { "Bottlenecks.CargoQueue.DEST_mail_TOOLTIP", "Mail (unsorted, local or outgoing) and mail returns. Mail to and from the outside goes through cargo stations, so a long mail queue delays the post service." },
                { "Bottlenecks.CargoQueue.DEST_other_TOOLTIP", "Destinations that no longer exist or fit none of the rows above." },
                { "Bottlenecks.CargoQueue.DEST_returning", "Returning to the station" },
                { "Bottlenecks.CargoQueue.DEST_returning_TOOLTIP", "Trucks on their way back to this station after a delivery or pickup, sometimes with a return load." },
                { "Bottlenecks.CargoQueue.ROAD_TITLE", "Station vehicles in use" },
                { "Bottlenecks.CargoQueue.ROAD_TOOLTIP", "Vehicles owned by this station that are out right now, out of the vehicles it has available: its delivery trucks, including the ones carrying mail. Vehicles that other companies send to collect goods here are not counted; see 'Inbound trucks'. Percentages are of the station's vehicles in use." },
                { "Bottlenecks.CargoQueue.ROAD_COUNT", "{COUNT}/{MAX}" },
                { "Bottlenecks.CargoQueue.ROAD_EMPTY", "None of the station's vehicles are in use" },
                { "Bottlenecks.CargoQueue.ROAD_DESTINATIONS", "Driving to" },
                { "Bottlenecks.CargoQueue.ROAD_PRODUCTS", "Carrying" },
                { "Bottlenecks.CargoQueue.TRUCKS", "{COUNT} trucks" },
                { "Bottlenecks.CargoQueue.TRUCK_ONE", "1 truck" },
                { "Bottlenecks.CargoQueue.QUEUE_PERCENT_TOOLTIP", "Percentages are of all waiting trips." },
                { "Bottlenecks.CargoQueue.LIMITED", "Efficiency {PERCENT}%: {AVAILABLE} of {MAX} vehicles available" },
                { "Bottlenecks.CargoQueue.LIMITED_TOOLTIP", "The building's efficiency limits how many of its vehicles it can run. 'Caused by' lists what lowers it most, worst first; the information tab shows all factors. Low stock does not limit the vehicles." },
                { "Bottlenecks.CargoQueue.LIMIT_CAUSE", "Caused by: {FACTORS}" },
                { "Bottlenecks.CargoQueue.DISPATCH_limit", "Waiting for a vehicle: all {AVAILABLE} available vehicles are out. The next trip leaves when one returns." },
                { "Bottlenecks.CargoQueue.DISPATCH_stopped", "No vehicles available (efficiency 0%): the game clears this queue." },
                { "Bottlenecks.CargoQueue.DISPATCH_sending", "Sending out vehicles" },
                { "Bottlenecks.CargoQueue.DISPATCH_TOOLTIP", "A station sends a vehicle only while fewer of its vehicles are out than it has available. Vehicles driving back or stuck in traffic keep their place until they return, so long trips and traffic jams make the queue grow. Higher efficiency, shorter trips and less traffic help it catch up." },
                { "Bottlenecks.CargoQueue.INBOUND_TITLE", "Inbound trucks" },
                { "Bottlenecks.CargoQueue.INBOUND_TOOLTIP", "Trucks of other companies, outside connections and post facilities that are driving to this station right now, to collect or deliver goods. The station's own trucks are under 'Station vehicles in use'." },
                { "Bottlenecks.CargoQueue.INBOUND_EMPTY", "No trucks on their way here" },
                { "Bottlenecks.CargoQueue.COLLECT_TITLE", "Coming to buy" },
                { "Bottlenecks.CargoQueue.COLLECT_TOOLTIP", "Buyers' trucks on their way to pick up goods they bought here (shown as 'Buying' on the truck): what the station is selling right now." },
                { "Bottlenecks.CargoQueue.DELIVER_TITLE", "Bringing goods in" },
                { "Bottlenecks.CargoQueue.DELIVER_TOOLTIP", "Trucks bringing goods to this station: from warehouses, other cargo stations, companies and post facilities ('Transporting' or 'Delivering' on the truck), and imports from outside connections ('Importing')." },
                { "Bottlenecks.CargoQueue.INBOUND_PRODUCTS", "By product" },
                { "Bottlenecks.CargoQueue.INBOUND_PRODUCTS_TOOLTIP", "Inbound trucks per product, including mail. Hover a number to see whose trucks they are. A truck carrying several products counts once for each." },
                { "Bottlenecks.CargoQueue.COL_COLLECT_TOOLTIP", "Buyers' trucks coming to pick up this product (shown as 'Buying' on the truck). Hover a number to see who is buying. Marked when the station is out of the product." },
                { "Bottlenecks.CargoQueue.COL_DELIVER_TOOLTIP", "Trucks bringing this product from warehouses, other cargo stations, companies and post facilities (shown as 'Transporting' or 'Delivering' on the truck). Hover a number to see where they come from." },
                { "Bottlenecks.CargoQueue.COL_IMPORT_TOOLTIP", "Trucks bringing this product into the city from an outside connection (shown as 'Importing' on the truck)." },
                { "Bottlenecks.CargoQueue.BUY_FROM", "{PRODUCT}: who is buying" },
                { "Bottlenecks.CargoQueue.DELIVER_FROM", "{PRODUCT}: where it comes from" },
                { "Bottlenecks.CargoQueue.WHO_warehouses", "Warehouses" },
                { "Bottlenecks.CargoQueue.WHO_imports", "Outside connections" },
                { "Bottlenecks.CargoQueue.WHO_stations", "Other cargo stations" },
                { "Bottlenecks.CargoQueue.WHO_companies", "Companies" },
                { "Bottlenecks.CargoQueue.WHO_mail", "Post facilities" },
                { "Bottlenecks.CargoQueue.WHO_other", "Other" },
                { "Bottlenecks.CargoQueue.SHOW_FEWER", "Show fewer" },
                { "Bottlenecks.Tab.TOOLTIP", "Bottlenecks" },
                { "Bottlenecks.CargoQueue.PRODUCTS", "Products in the queue" },
                { "Bottlenecks.CargoQueue.TRIPS", "{COUNT} trips" },
                { "Bottlenecks.CargoQueue.TRIP_ONE", "1 trip" },
                { "Bottlenecks.CargoQueue.EXPORTS", "{COUNT} export" },
                { "Bottlenecks.CargoQueue.OUT_OF_STOCK", "Out of stock" },
                { "Bottlenecks.CargoQueue.MORE_PRODUCTS", "+{COUNT} more products" },


                { "Notifications.TITLE[Bottlenecks.TrainBlocked]", "Train blocked" },
                { "Notifications.DESCRIPTION[Bottlenecks.TrainBlocked]", "This train has been held at a signal, junction or crossing for a long time. Check the track layout ahead of it." },
                { "Notifications.TITLE[Bottlenecks.TrainQueued]", "Train waiting for a platform" },
                { "Notifications.DESCRIPTION[Bottlenecks.TrainQueued]", "This train has been waiting a while for a free station platform. The station may be close to capacity." },
                { "Notifications.TITLE[Bottlenecks.TrainDespawned]", "Train deadlock" },
                { "Notifications.DESCRIPTION[Bottlenecks.TrainDespawned]", "Trains are blocking each other here. With 'Hold deadlocked trains' on they stay until you fix the track; otherwise the game removes them. Where trains were removed, the marker stays for a while; click it to dismiss it." },
                { "Notifications.TITLE[Bottlenecks.CargoNotSelling]", "Cargo station not selling" },
                { "Notifications.DESCRIPTION[Bottlenecks.CargoNotSelling]", "Not critical. This station has had 10 or more truck trips queued for a while, so companies buy elsewhere for now, often by importing. This is common at busy stations. If it happens a lot, shorter truck routes, more rail connections or industry closer to the station help. Bulk freight optimisation (Options > Bottlenecks) frees up station trucks by sending cargo between connected stations by cargo line." },
                { "Notifications.TITLE[Bottlenecks.CargoOverloaded]", "Cargo station overloaded" },
                { "Notifications.DESCRIPTION[Bottlenecks.CargoOverloaded]", "This station's trucks are falling behind: its queue is several rounds long and growing. Check the roads around it for congestion, connect it to other stations by cargo rail line, and make sure it has all its workers and trucks. Bulk freight optimisation (Options > Bottlenecks) frees up station trucks by sending cargo between connected stations by cargo line." },
                { "Notifications.TITLE[Bottlenecks.CargoBacklogged]", "Cargo station backlogged" },
                { "Notifications.DESCRIPTION[Bottlenecks.CargoBacklogged]", "This station has a runaway truck backlog that will not clear by itself. It has stopped selling and also delays mail to and from the outside. Fix the cause first (for example a traffic jam), then clear it under Options > Bottlenecks > Reset cargo transfers. Save first. Bulk freight optimisation on the same page frees up station trucks by sending cargo between connected stations by cargo line." },
            };
        }

        public void Unload()
        {
        }
    }
}
