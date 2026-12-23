import { ModRegistrar } from "cs2/modding";
import { CargoQueueSection } from "./cargo-queue-section";

// The info panel picks a renderer per section by the C# section's full type name.
const SECTIONS = "game-ui/game/components/selected-info-panel/selected-info-sections/selected-info-sections.tsx";

const register: ModRegistrar = (moduleRegistry) => {
  moduleRegistry.extend(SECTIONS, "selectedInfoSectionComponents", (components: any) => {
    components["Bottlenecks.Systems.CargoQueueSection"] = CargoQueueSection;
    return components;
  });
};

export default register;
