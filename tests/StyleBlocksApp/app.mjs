import { open } from "./browser/StyleBlocksApp.mjs";

const app = await open();
app.start();
document.documentElement.dataset.ready = "";
