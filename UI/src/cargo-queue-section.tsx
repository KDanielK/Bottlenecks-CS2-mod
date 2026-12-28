import { getModule } from "cs2/modding";
import { useLocalization } from "cs2/l10n";
import { Tooltip } from "cs2/ui";
import { useState } from "react";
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

interface InboundProduct {
  resource: string;
  collect: number;
  deliver: number;
  import: number;
  inStock: boolean;
  collectFrom: Destination[];
  deliverFrom: Destination[];
}

interface EfficiencyFactor {
  factor: string;
  value: number;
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
  collecting: number;
  delivering: number;
  inboundProducts: InboundProduct[];
  otherInboundProducts: number;
}

const KEY = "Bottlenecks.CargoQueue.";

// Rows shown before "+N more products".
const PRODUCT_ROWS = 8;
const INBOUND_ROWS = 10;

const resourceIcon = (resource: string) => `Media/Game/Resources/${resource}.svg`;

// Lists default to empty, so data from a different mod version (e.g. a local build next to the subscribed copy)
// can never crash the game's UI.
const LISTS = [
  "destinations",
  "products",
  "roadDestinations",
  "roadProducts",
  "efficiencyFactors",
  "inboundProducts",
] as const;

export const CargoQueueSection = (raw: CargoQueueSectionProps) => {
  const props = { ...raw } as CargoQueueSectionProps;
  for (const key of LISTS) {
    if (!Array.isArray(props[key])) {
      (props as any)[key] = [];
    }
  }

  const { translate } = useLocalization();
  // Which product lists are expanded (all rows) instead of showing the first rows and "+N more products".
  const [expanded, setExpanded] = useState<Record<string, boolean>>({});
  const toggle = (list: string) => setExpanded((e) => ({ ...e, [list]: !e[list] }));
  const visibleRows = <T,>(list: string, rows: T[], limit: number) => (expanded[list] ? rows : rows.slice(0, limit));
  // The "+N more products" / "Show fewer" row under a list, clickable.
  const moreRow = (list: string, total: number, limit: number) =>
    total > limit ? (
      <InfoRow
        left={
          <div className={styles.more} onClick={() => toggle(list)}>
            {expanded[list] ? t("SHOW_FEWER", "Show fewer") : t("MORE_PRODUCTS", "+{COUNT} more products", { COUNT: total - limit })}
          </div>
        }
        subRow={true}
        disableFocus={true}
      />
    ) : null;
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
  const destinationRows = (destinations: Destination[], total: number, prefix = "DEST_") =>
    destinations.map((d) => (
      <InfoRow
        key={d.kind}
        left={t(prefix + d.kind, d.kind)}
        right={`${d.trips} (${percent(d.trips, total)}%)`}
        tooltip={t(prefix + d.kind + "_TOOLTIP", "")}
        subRow={true}
        disableFocus={true}
      />
    ));

  const productRows = (list: string, products: Product[], trucks: boolean, markStock = !trucks) => (
    <>
      {visibleRows(list, products, PRODUCT_ROWS).map((p) => (
        <InfoRow
          key={p.resource}
          icon={resourceIcon(p.resource)}
          left={resourceName(p.resource)}
          right={
            <span className={!markStock || p.inStock ? undefined : styles.warning}>
              {join([
                trucks ? trucksText(p.trips) : tripsText(p.trips),
                p.exports > 0 && t("EXPORTS", "{COUNT} export", { COUNT: p.exports }),
                markStock && !p.inStock && t("OUT_OF_STOCK", "Out of stock"),
              ])}
            </span>
          }
          subRow={true}
          disableFocus={true}
        />
      ))}
      {moreRow(list, products.length, PRODUCT_ROWS)}
    </>
  );

  // Stations without vehicles of their own (e.g. road-only cargo stations) never queue trips:
  // only the inbound traffic applies to them.
  const ownVehicles = props.trucks > 0 || props.inUse > 0 || props.queued > 0;

  return (
    <>
      {ownVehicles && (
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
            {productRows("road", props.roadProducts, true)}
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
            {productRows("queue", props.products, false)}
          </>
        )}
      </InfoSection>
      </>
      )}

      {/* Other companies' trucks driving to this station: to collect goods, or to bring goods in. */}
      <InfoSection focusKey={undefined} disableFocus={true}>
        <InfoRow
          left={t("INBOUND_TITLE", "Inbound trucks")}
          right={props.collecting + props.delivering}
          tooltip={t("INBOUND_TOOLTIP", "")}
          uppercase={true}
          disableFocus={true}
        />
        {props.collecting + props.delivering === 0 && (
          <InfoRow left={t("INBOUND_EMPTY", "No trucks on their way here")} subRow={true} disableFocus={true} />
        )}
        <InfoRow
          left={t("COLLECT_TITLE", "Coming to buy")}
          right={props.collecting}
          tooltip={t("COLLECT_TOOLTIP", "")}
          uppercase={true}
          disableFocus={true}
        />
        <InfoRow
          left={t("DELIVER_TITLE", "Bringing goods in")}
          right={props.delivering}
          tooltip={t("DELIVER_TOOLTIP", "")}
          uppercase={true}
          disableFocus={true}
        />
        {props.inboundProducts.length > 0 && (
          <>
            <InfoRow
              left={t("INBOUND_PRODUCTS", "By product")}
              right={
                <div className={styles.columns}>
                  {/* The game's own truck states, so the headers match what a clicked truck shows, in every language. */}
                  {([
                    ["COLLECT", "Buying"],
                    ["DELIVER", "Transporting"],
                    ["IMPORT", "Importing"],
                  ] as const).map(([c, state]) => (
                    <Tooltip key={c} tooltip={t("COL_" + c + "_TOOLTIP", "")}>
                      <div className={[styles.column, styles.header].join(" ")}>
                        {translate(`SelectedInfoPanel.VEHICLE_STATES[${state}]`, state) ?? state}
                      </div>
                    </Tooltip>
                  ))}
                </div>
              }
              tooltip={t("INBOUND_PRODUCTS_TOOLTIP", "")}
              uppercase={true}
              noShrinkRight={true}
              disableFocus={true}
            />
            {visibleRows("inbound", props.inboundProducts, INBOUND_ROWS).map((p) => {
              const outOfStock = p.collect > 0 && !p.inStock;
              const name = resourceName(p.resource);
              // Hover a number: whose trucks they are.
              const breakdown = (titleKey: string, titleFallback: string, from: Destination[] | undefined) =>
                from && from.length > 0 ? (
                  <div>
                    <div className={styles.breakdownTitle}>{t(titleKey, titleFallback, { PRODUCT: name })}</div>
                    {from.map((f) => (
                      <div key={f.kind}>{`${t("WHO_" + f.kind, f.kind)}: ${f.trips}`}</div>
                    ))}
                  </div>
                ) : undefined;
              const cell = (n: number, tooltip?: JSX.Element, warn = false) => {
                const content = (
                  <div className={[styles.column, n === 0 ? styles.zero : "", warn ? styles.warning : ""].join(" ")}>
                    {n === 0 ? "\u2013" : n}
                  </div>
                );
                return tooltip && n > 0 ? <Tooltip tooltip={tooltip}>{content}</Tooltip> : content;
              };
              return (
                <InfoRow
                  key={p.resource}
                  icon={resourceIcon(p.resource)}
                  left={<span className={outOfStock ? styles.warning : undefined}>{name}</span>}
                  right={
                    <div className={styles.columns}>
                      {cell(p.collect, breakdown("BUY_FROM", "{PRODUCT}: who is buying", p.collectFrom), outOfStock)}
                      {cell(p.deliver, breakdown("DELIVER_FROM", "{PRODUCT}: where it comes from", p.deliverFrom))}
                      {cell(p.import)}
                    </div>
                  }
                  tooltip={outOfStock ? t("OUT_OF_STOCK", "Out of stock") : undefined}
                  subRow={true}
                  noShrinkRight={true}
                  disableFocus={true}
                />
              );
            })}
            {moreRow("inbound", props.inboundProducts.length, INBOUND_ROWS)}
          </>
        )}
      </InfoSection>
    </>
  );
};
