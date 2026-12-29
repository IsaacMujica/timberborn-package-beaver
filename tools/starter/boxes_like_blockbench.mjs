// The way Blockbench saves: boxes on nested groups, no skin, 1/16 size, animations that move the groups, STEP and LINEAR keys. Written with the same three.js exporter.
globalThis.FileReader=class{readAsArrayBuffer(b){b.arrayBuffer().then(r=>{this.result=r;this.onloadend()})}readAsDataURL(b){b.arrayBuffer().then(r=>{this.result='data:;base64,'+Buffer.from(r).toString('base64');this.onloadend()})}};
import * as T from 'three';import {GLTFExporter} from 'three/examples/jsm/exporters/GLTFExporter.js';import fs from 'fs';
const k=1/16,mat=new T.MeshStandardMaterial({color:0x885533,side:T.DoubleSide});
function group(n,x,y,z,p){const g=new T.Object3D();g.name=n;g.position.set(x*k,y*k,z*k);p.add(g);return g}
function box(p,w,h,d,x,y,z){const m=new T.Mesh(new T.BoxGeometry(w*k,h*k,d*k),mat);m.name='cube';m.position.set(x*k,y*k,z*k);p.add(m)}
const s=new T.Scene();s.name='model';const body=group('body',0,2,0,s);box(body,3,4,2,0,2,0);const head=group('head',0,4,0,body);box(head,2,2,2,0,1,.5);
const a=group('left_arm',1.5,3.5,0,body);box(a,1,3,1,.5,-1.5,0);const l=group('left_leg',.8,0,0,body);box(l,1,2,1,0,-1,0);const t=group('tail',0,.5,-1,body);box(t,2,.5,4,0,0,-2);
const q=(x)=>new T.Quaternion().setFromEuler(new T.Euler(x,0,0)).toArray();
const clip=new T.AnimationClip('animation.walk',1,[new T.QuaternionKeyframeTrack('left_leg.quaternion',[0,.5,1],[...q(-.6),...q(.6),...q(-.6)]),new T.VectorKeyframeTrack('body.position',[0,.5,1],[0,2*k,0,0,2.4*k,0,0,2*k,0],T.InterpolateDiscrete)]);
s.updateMatrixWorld(true);
const e=await new GLTFExporter().parseAsync(s,{binary:true,animations:[clip]});fs.writeFileSync(process.argv[2],Buffer.from(e));
// what three itself shows at a quarter second
const mix=new T.AnimationMixer(s);mix.clipAction(clip).play();mix.setTime(.25);s.updateMatrixWorld(true);const o=[];s.traverse(m=>{if(m.isMesh){const p=m.geometry.attributes.position;for(let i=0;i<p.count;i++){const v=new T.Vector3().fromBufferAttribute(p,i).applyMatrix4(m.matrixWorld);o.push([-v.x,v.y,v.z])}}});fs.writeFileSync('/tmp/w/pb/boxes.json',JSON.stringify(o));
