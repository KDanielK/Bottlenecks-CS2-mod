// Copies the game's UI type definitions (cs2/*) from the installed modding toolchain into ./types.
// They belong to the game, so they are not committed; the build fetches them from the local install.
const fs = require("fs");
const path = require("path");

const installPath = process.env.CSII_INSTALLATIONPATH;
if (!installPath) {
  throw "CSII_INSTALLATIONPATH environment variable is not set, ensure the CSII Modding Toolchain is installed correctly";
}

const source = path.join(installPath, "Cities2_Data", "Content", "Game", ".ModdingToolchain", "npx-create-csii-ui-mod", "template", "types");
const target = path.join(__dirname, "..", "types");

fs.mkdirSync(target, { recursive: true });
for (const file of fs.readdirSync(source)) {
  fs.copyFileSync(path.join(source, file), path.join(target, file));
}
