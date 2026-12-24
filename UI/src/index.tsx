import { ModRegistrar } from "cs2/modding";
import { useLocalization } from "cs2/l10n";
import { CargoQueueSection } from "./cargo-queue-section";
import tabIcon from "./images/bottlenecks-tab.svg";

// The info panel picks a renderer per section by the C# section's full type name.
const SECTIONS = "game-ui/game/components/selected-info-panel/selected-info-sections/selected-info-sections.tsx";
const TABS = "game-ui/game/components/selected-info-panel/selected-info-panel-tabs.tsx";

// Sections shown in the Bottlenecks tab instead of the default (information) tab.
const TAB_ID = "Bottlenecks";
const TAB_SECTIONS = ["Bottlenecks.Systems.CargoQueueSection"];

const TabTooltip = () => {
  const { translate } = useLocalization();
  return <>{translate("Bottlenecks.Tab.TOOLTIP", "Bottlenecks")}</>;
};

const register: ModRegistrar = (moduleRegistry) => {
  moduleRegistry.extend(SECTIONS, "selectedInfoSectionComponents", (components: any) => {
    components["Bottlenecks.Systems.CargoQueueSection"] = CargoQueueSection;
    return components;
  });

  // Add the tab after the game's own non-debug tabs. It is only shown when the selection has one of its sections.
  moduleRegistry.extend(TABS, "SELECTED_INFO_PANEL_TABS", ((tabs: any[]) => {
    const tab = {
      id: TAB_ID,
      icon: tabIcon,
      tooltip: <TabTooltip />,
      sections: TAB_SECTIONS,
      isVisible: (e: { hasSections: boolean }) => e.hasSections,
    };
    const result = [...tabs];
    const debugTab = result.findIndex((t) => typeof t.id === "number" && t.id >= 4);
    result.splice(debugTab < 0 ? result.length : debugTab, 0, tab);
    return result;
  }) as any);

  // The game maps sections to tabs once at startup, so route our sections here.
  moduleRegistry.extend(TABS, "getSectionTab", ((getSectionTab: (type: string) => any) => (type: string) =>
    TAB_SECTIONS.includes(type) ? TAB_ID : getSectionTab(type)) as any);
};

export default register;
