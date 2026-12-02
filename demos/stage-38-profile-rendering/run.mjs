import { run } from "../../scripts/toolchain.mjs";

run(process.execPath, ["scripts/winforms-textbox.mjs", "--benchmark",
    ...process.argv.filter(arg => arg === "--capture-windows")]);
