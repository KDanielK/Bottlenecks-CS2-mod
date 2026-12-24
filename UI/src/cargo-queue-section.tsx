import { getModule } from "cs2/modding";
import { useLocalization } from "cs2/l10n";
import styles from "./cargo-queue-section.module.scss";

// Vanilla info panel building blocks, shared with the game's own sections.
const InfoSection: any = getModule(
  "game-ui/game/components/selected-info-panel/shared-components/info-section/info-section.tsx",
  "InfoSection"
);
const InfoRow: any = getModule(
  "game-ui/game/components/selected-info-panel/shared-components/info-row/info-row.tsx",
  "InfoRow"
);

interface Destination {
  kind: string;
  trips: number;
}

interface Product {
  resource: string;
  trips: number;
  exports: number;
  inStock: boolean;
}

interface EfficiencyFactor {
  factor: string;
  value: number;
}

interface BuyerProduct {
  resource: string;
  buyers: number;
  inStock: boolean;
  stored: boolean;
}

// Written by Bottlenecks.Systems.CargoQueueSection.OnWriteProperties.
export interface CargoQueueSectionProps {
  queued: number;
  trucks: number;
  available: number;
  inUse: number;
  efficiency: number;
  efficiencyFactors: EfficiencyFactor[];
  dispatch: "idle" | "sending" | "limit" | "stopped";
  tripsPerTruck: number;
  notSelling: boolean;
  sellingLimit: number;
  destinations: Destination[];
  products: Product[];
  otherProducts: number;
  onRoad: number;
  roadDestinations: Destination[];
  roadProducts: Product[];
  otherRoadProducts: number;
  buyers: number;
  buyerProducts: BuyerProduct[];
  otherBuyerProducts: number;
}

const KEY = "Bottlenecks.CargoQueue.";

const resourceIcon = (resource: string) => `Media/Game/Resources/${resource}.svg`;

export const CargoQueueSection = (props: CargoQueueSectionProps) => {
  const { translate } = useLocalization();
  const t = (id: string, fallback: string, args?: Record<string, number | string>) => {
    let text = translate(KEY + id, fallback) ?? fallback;
    if (args) {
      for (const name in args) {
        text = text.replace(`{${name}}`, String(args[name]));
      }
    }
    return text;
  };
  const resourceName = (resource: string) => translate(`Resources.TITLE[${resource}]`, resource) ?? resource;
  const percent = (count: number, total: number) => (total > 0 ? Math.round((count * 100) / total) : 0);
  const join = (parts: (string | false)[]) => parts.filter((p) => p).join(" · ");
  const trucksText = (n: number) => (n === 1 ? t("TRUCK_ONE", "1 truck") : t("TRUCKS", "{COUNT} trucks", { COUNT: n }));
  const tripsText = (n: number) => (n === 1 ? t("TRIP_ONE", "1 trip") : t("TRIPS", "{COUNT} trips", { COUNT: n }));

  // Every destination is listed, also at 0: a 0% is a signal too.
  const destinationRows = (destinations: Destination[], total: number) =>
    destinations.map((d) => (
      <InfoRow
        key={d.kind}
        left={t("DEST_" + d.kind, d.kind)}
        right={`${d.trips} (${percent(d.trips, total)}%)`}
        tooltip={t("DEST_" + d.kind + "_TOOLTIP", "")}
        subRow={true}
        disableFocus={true}
      />
    ));

  const productRows = (products: Product[], others: number, trucks: boolean) => (
    <>
      {products.map((p) => (
        <InfoRow
          key={p.resource}
          icon={resourceIcon(p.resource)}
          left={resourceName(p.resource)}
          right={
            <span className={trucks || p.inStock ? undefined : styles.warning}>
              {join([
                trucks ? trucksText(p.trips) : tripsText(p.trips),
                p.exports > 0 && t("EXPORTS", "{COUNT} export", { COUNT: p.exports }),
                !trucks && !p.inStock && t("OUT_OF_STOCK", "Out of stock"),
              ])}
            </span>
          }
          subRow={true}
          disableFocus={true}
        />
      ))}
      {others > 0 && (
        <InfoRow
          left={t("MORE_PRODUCTS", "+{COUNT} more products", { COUNT: others })}
          subRow={true}
          subRowDimmed={true}
          disableFocus={true}
        />
      )}
    </>
  );

  return (
    <>
      {/* Now: the station's trucks that are driving. */}
      <InfoSection focusKey={undefined} disableFocus={true}>
        <InfoRow
          left={t("ROAD_TITLE", "Station vehicles in use")}
          right={props.trucks > 0 ? t("ROAD_COUNT", "{COUNT}/{MAX}", { COUNT: props.inUse, MAX: props.available }) : props.inUse}
          tooltip={t("ROAD_TOOLTIP", "")}
          uppercase={true}
          disableFocus={true}
        />
        {props.available < props.trucks && (
          <InfoRow
            left={
              <span className={styles.warning}>
                {t("LIMITED", "Efficiency {PERCENT}%: {AVAILABLE} of {MAX} vehicles available", {
                  PERCENT: props.efficiency,
                  AVAILABLE: props.available,
                  MAX: props.trucks,
                })}
              </span>
            }
            tooltip={t("LIMITED_TOOLTIP", "")}
            subRow={true}
            disableFocus={true}
          />
        )}
        {props.available < props.trucks && props.efficiencyFactors.length > 0 && (
          <InfoRow
            left={t("LIMIT_CAUSE", "Caused by: {FACTORS}", {
              // Same factor names as the game's own efficiency section.
              FACTORS: props.efficiencyFactors
                .map(
                  (f) =>
                    `${translate(`SelectedInfoPanel.EFFICIENCY_FACTORS[${f.factor}]`, f.factor) ?? f.factor} −${-f.value}%`
                )
                .join(" · "),
            })}
            tooltip={t("LIMITED_TOOLTIP", "")}
            subRow={true}
            disableFocus={true}
          />
        )}
        {props.onRoad === 0 && <InfoRow left={t("ROAD_EMPTY", "None of the station's vehicles are in use")} subRow={true} disableFocus={true} />}
        <InfoRow left={t("ROAD_DESTINATIONS", "Driving to")} uppercase={true} tooltip={t("ROAD_TOOLTIP", "")} disableFocus={true} />
        {destinationRows(props.roadDestinations, props.onRoad)}
        {props.roadProducts.length > 0 && (
          <>
            <InfoRow left={t("ROAD_PRODUCTS", "Carrying")} uppercase={true} disableFocus={true} />
            {productRows(props.roadProducts, props.otherRoadProducts, true)}
          </>
        )}
      </InfoSection>

      {/* Next: trips waiting for a free truck. */}
      <InfoSection focusKey={undefined} disableFocus={true}>
        <InfoRow
          left={t("TITLE", "Station truck queue")}
          right={props.queued}
          tooltip={t("TITLE_TOOLTIP", "")}
          uppercase={true}
          disableFocus={true}
        />
        {props.trucks > 0 && props.queued > 0 && (
          <InfoRow
            left={t("QUEUED", "Queued trips")}
            right={t("PER_TRUCK", "{COUNT} per truck", { COUNT: props.tripsPerTruck })}
            subRow={true}
            disableFocus={true}
          />
        )}
        {props.dispatch !== "idle" && (
          <InfoRow
            left={
              <span className={props.dispatch === "sending" ? undefined : styles.warning}>
                {t("DISPATCH_" + props.dispatch, props.dispatch, { AVAILABLE: props.available })}
              </span>
            }
            tooltip={t("DISPATCH_TOOLTIP", "")}
            subRow={true}
            subRowDimmed={props.dispatch === "sending"}
            disableFocus={true}
          />
        )}
        {props.notSelling && (
          <InfoRow
            left={
              <span className={styles.warning}>
                {t("NOT_SELLING", "Not selling: {LIMIT} or more trips queued", { LIMIT: props.sellingLimit })}
              </span>
            }
            subRow={true}
            disableFocus={true}
          />
        )}
        {props.queued === 0 && <InfoRow left={t("EMPTY", "No trips waiting")} subRow={true} disableFocus={true} />}
        <InfoRow
          left={t("DESTINATIONS", "Waiting trips go to")}
          uppercase={true}
          tooltip={t("QUEUE_PERCENT_TOOLTIP", "")}
          disableFocus={true}
        />
        {destinationRows(props.destinations, props.queued)}
        {props.products.length > 0 && (
          <>
            <InfoRow left={t("PRODUCTS", "Products in the queue")} uppercase={true} disableFocus={true} />
            {productRows(props.products, props.otherProducts, false)}
          </>
        )}
      </InfoSection>

      {/* Companies waiting to collect goods from this station with their own trucks. */}
      <InfoSection focusKey={undefined} disableFocus={true}>
        <InfoRow
          left={t("BUYERS", "Buyers waiting (their own vehicles)")}
          right={props.buyers > 0 ? props.buyers : t("NO_BUYERS", "None")}
          tooltip={t("BUYERS_TOOLTIP", "")}
          uppercase={true}
          disableFocus={true}
        />
        {props.buyerProducts.map((b) => (
          <InfoRow
            key={b.resource}
            icon={resourceIcon(b.resource)}
            left={resourceName(b.resource)}
            right={
              <span className={b.stored && b.inStock ? undefined : styles.warning}>
                {join([
                  b.buyers === 1 ? t("BUYER_ONE", "1 buyer") : t("BUYER_COUNT", "{COUNT} buyers", { COUNT: b.buyers }),
                  !b.stored && t("NOT_STORED", "Not stored here"),
                  b.stored && !b.inStock && t("OUT_OF_STOCK", "Out of stock"),
                ])}
              </span>
            }
            subRow={true}
            disableFocus={true}
          />
        ))}
        {props.otherBuyerProducts > 0 && (
          <InfoRow
            left={t("MORE_PRODUCTS", "+{COUNT} more products", { COUNT: props.otherBuyerProducts })}
            subRow={true}
            subRowDimmed={true}
            disableFocus={true}
          />
        )}
      </InfoSection>
    </>
  );
};
