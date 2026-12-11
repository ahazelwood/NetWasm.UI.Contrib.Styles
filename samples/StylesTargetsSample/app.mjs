// Relative to this module, so the site works at "/" and under a sub-path.
import { open } from "./browser/StylesTargetsSample.mjs";

const app = await open();
app.start();
document.documentElement.dataset.ready = "";
