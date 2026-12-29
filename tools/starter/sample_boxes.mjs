// The sixth sample body: only boxes on nested groups, as Blockbench saves them, looking towards -z. Usage: node sample_boxes.mjs <file.glb>   (needs `npm install three`)
globalThis.FileReader = class { readAsArrayBuffer(b) { b.arrayBuffer().then(r => { this.result = r; this.onloadend(); }); } };
import fs from 'fs';
import * as T from 'three';
import { GLTFExporter } from 'three/examples/jsm/exporters/GLTFExporter.js';

const unit = 1 / 16, fur = new T.MeshStandardMaterial({ color: 0x885533, side: T.DoubleSide }), scene = new T.Scene();
function group(name, x, y, z, parent) { const g = new T.Object3D(); g.name = name; g.position.set(x * unit, y * unit, z * unit); parent.add(g); return g; }
function box(parent, w, h, d, x, y, z) { const m = new T.Mesh(new T.BoxGeometry(w * unit, h * unit, d * unit), fur); m.name = 'cube'; m.position.set(x * unit, y * unit, z * unit); parent.add(m); }

const body = group('body', 0, 2, 0, scene); box(body, 3.2, 2.6, 2.6, 0, .9, .2);
const chest = group('chest', 0, 2.2, 0, body); box(chest, 2.6, 2.4, 2, 0, 1, 0);
const head = group('head', 0, 2.2, 0, chest); box(head, 2, 1.8, 2, 0, .7, -.4); box(head, 1.2, .8, 1, 0, .4, -1.8);
for (const [side, x] of [['left', -1], ['right', 1]]) {
  const arm = group(side + '_arm', 1.5 * x, 1.6, -.2, chest); box(arm, .8, 1.6, .8, .2 * x, -.7, 0);
  const hand = group(side + '_forearm', .2 * x, -1.4, 0, arm); box(hand, .7, 1.4, .7, 0, -.6, -.1);
  const leg = group(side + '_leg', .9 * x, 0, 0, body); box(leg, 1.1, 1.2, 1.2, 0, -.5, 0);
  const shin = group(side + '_shin', 0, -1, 0, leg); box(shin, .8, .8, .8, 0, -.4, .1);
  const foot = group(side + '_foot', 0, -.7, 0, shin); box(foot, 1, .4, 1.8, 0, -.1, -.4);
}
const tail = group('tail', 0, .2, 1.4, body); box(tail, 1.2, .6, 1.8, 0, 0, .8);
const end = group('tail_end', 0, 0, 1.7, tail); box(end, 1.8, .4, 2, 0, 0, 1);
scene.updateMatrixWorld(true);
fs.writeFileSync(process.argv[2], Buffer.from(await new GLTFExporter().parseAsync(scene, { binary: true })));
