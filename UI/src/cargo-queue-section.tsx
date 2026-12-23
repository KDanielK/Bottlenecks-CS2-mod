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
  tripsPerTruck: number;
  notSelling: boolean;
  sellingLimit: number;
  destinations: Destination[];
  products: Product[];
  otherProducts: number;
  buyers: number;
  buyerProducts: BuyerProduct[];
  otherBuyerProducts: number;
}

const KEY = "Bottlenecks.CargoQueue.";

const resourceIcon = (resource: string) => `Media/Game/Resources/${resource}.svg`;

export const CargoQueueSection = (props: CargoQueueSectionProps) => {
  const { translate } = useLocalization();
  const t = (id: string, fallback: string, args?: Record<string, number>) => {
    let text = translate(KEY + id, fallback) ?? fallback;
    if (args) {
      for (const name in args) {
        text = text.replace(`{${name}}`, String(args[name]));
      }
    }
    return text;
  };
  const resourceName = (resource: string) => translate(`Resources.TITLE[${resource}]`, resource) ?? resource;
  const percent = (trips: number) => (props.queued > 0 ? Math.round((trips * 100) / props.queued) : 0);
  const join = (parts: (string | false)[]) => parts.filter((p) => p).join(" · ");

  return (
    <InfoSection focusKey={undefined} disableFocus={true}>
      <InfoRow
        left={t("TITLE", "Truck queue")}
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
      {props.queued === 0 && <InfoRow left={t("EMPTY", "No trips queued")} subRow={true} disableFocus={true} />}

      {props.destinations.length > 0 && (
        <>
          <InfoRow left={t("DESTINATIONS", "Trucks drive to")} uppercase={true} disableFocus={true} />
          {props.destinations.map((d) => (
            <InfoRow
              key={d.kind}
              left={t("DEST_" + d.kind, d.kind)}
              right={`${d.trips} (${percent(d.trips)}%)`}
              subRow={true}
              disableFocus={true}
            />
          ))}
        </>
      )}

      {props.products.length > 0 && (
        <>
          <InfoRow left={t("PRODUCTS", "Products in the queue")} uppercase={true} disableFocus={true} />
          {props.products.map((p) => (
            <InfoRow
              key={p.resource}
              icon={resourceIcon(p.resource)}
              left={resourceName(p.resource)}
              right={
                <span className={p.inStock ? undefined : styles.warning}>
                  {join([
                    p.trips === 1 ? t("TRIP_ONE", "1 trip") : t("TRIPS", "{COUNT} trips", { COUNT: p.trips }),
                    p.exports > 0 && t("EXPORTS", "{COUNT} export", { COUNT: p.exports }),
                    !p.inStock && t("OUT_OF_STOCK", "Out of stock"),
                  ])}
                </span>
              }
              subRow={true}
              disableFocus={true}
            />
          ))}
          {props.otherProducts > 0 && (
            <InfoRow
              left={t("MORE_PRODUCTS", "+{COUNT} more products", { COUNT: props.otherProducts })}
              subRow={true}
              subRowDimmed={true}
              disableFocus={true}
            />
          )}
        </>
      )}

      <InfoRow
        left={t("BUYERS", "Buyers waiting")}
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
  );
};
