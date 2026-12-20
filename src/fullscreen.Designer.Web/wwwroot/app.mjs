import './once.mjs';
import { open } from './browser/Designer.mjs';

const page = await open();
globalThis.attachDesigner(document.getElementById('app'), page);
page.start();
