// Original indexed studies for the cottage. Regenerate with node scripts/atelier/room.mjs.
// Rectangles are in atlas pixels. Their matching placements are in ChaosCottageDetails.cs.
import { orchard } from './orchard.mjs';
import { railway } from './railway.mjs';
import { strand } from './strand.mjs';
import sharp from 'sharp';
import { weave } from './caravan-loom.mjs';
import { fileURLToPath } from 'node:url';

const pixels = Buffer.alloc(1024 * 1024 * 4);
let seed = 1237;
const roll = () => ((seed = (Math.imul(1664525, seed) + 1013904223) >>> 0) / 4294967296);
const tau = Math.PI * 2;
const ochre = [0x583524,0x865236,0xb37b46,0xd6a566,0xeac990,0xf5e1b5];
const red = [0x492632,0x6a2c31,0x853836,0xaa4c39,0xc67047,0xe09c67];
const green = [0x182e2c,0x29443a,0x415c40,0x647344,0x879752,0xb8b669];
const blue = [0x1a2132,0x283248,0x374967,0x55697f,0x7d979c,0xb1c4ba];
const brass = [0x492c23,0x7b4125,0xa8622e,0xde8b3c,0xf6bf60,0xffe4a2];

function tile(x0, y0, width, height, paint) {
  function dot(x, y, c) {
    x = Math.round(x); y = Math.round(y);
    if (x < 0 || y < 0 || x >= width || y >= height) return;
    const i = (x + x0 + (y + y0) * 1024) * 4;
    pixels[i] = c >> 16; pixels[i+1] = c >> 8; pixels[i+2] = c; pixels[i+3] = 255;
  }
  function rect(x, y, w, h, c) {
    for (let j = 0; j < h; j++) for (let i = 0; i < w; i++) dot(x+i,y+j,c);
  }
  function line(x, y, u, v, c) {
    const steps = Math.ceil(Math.max(1,Math.abs(x-u),Math.abs(y-v)));
    for (let i = 0; i <= steps; i++) dot(x+(u-x)*i/steps,y+(v-y)*i/steps,c);
  }
  function oval(x, y, w, h, c) {
    for (let i = -h; i <= h; i++) {
      const r = Math.round(w * Math.sqrt(1-(i/h)**2));
      line(x-r,y+i,x+r,y+i,c);
    }
  }
  function border(x,y,w,h,c) {
    rect(x,y,w,1,c); rect(x,y+h-1,w,1,c); rect(x,y,1,h,c); rect(x+w-1,y,1,h,c);
  }
  paint({dot,rect,line,oval,border});
}

// Hand-knotted runner. Leave a broad quiet field around the three stepped diamonds.
tile(0,0,256,144,({dot,line})=>{
  const indigo = [0x21273b,0x323c52,0x404c66,0x667380];
  for (let y=1; y<143; y++) {
    const fade = roll();
    for (let x=7; x<249; x++) {
      const dx = Math.abs(x-127.5), dy = Math.abs(y-71.5);
      const edge = Math.floor(Math.min(120.5-dx,70.5-dy));
      let dye = blue, tone = 1;
      const border = Math.floor(dx-50.5 > dy ? y : x);
      if (edge<3 || edge===7 || edge===17) { dye=red; tone=2; }
      if (edge===4 || edge===14 || edge===20) { dye=ochre; tone=2; }
      if (edge>7 && edge<14) {
        dye=red; tone=1;
        const k = Math.abs(border%12-6) + Math.abs(edge-11);
        if (k===3 || k===4) { dye=ochre; tone=3; }
        if (k<3) { dye=blue; tone=2; }
      }
      if (edge>21) {
        const step = Math.floor(Math.min(dx*.74,Math.abs(dx-68)) / 3) + Math.floor(dy / 3);
        tone = (Math.floor(dx/5)+Math.floor(dy/5))%2 && dy>36 ? 2 : 1;
        if (step<=10) { dye=red; tone=2; }
        if (step===10 || step===4) { dye=ochre; tone=3; }
        if (step===8 || step<4) { dye=blue; tone=2; }
        if (step===1 || (step===6 && (dy<3 || Math.abs(dx-68)<3))) { dye=ochre; tone=4; }
        if (Math.abs(dx-96)+Math.abs(dy-40)<9) { dye=red; tone=2; }
      }
      const wear = roll()+fade*.35;
      tone = Math.max(0,Math.min(5,tone+(wear>1.27)-(wear<.094)));
      const field = dye === blue ? indigo : dye;
      dot(x,y,field[tone]);
    }
    if (y%3) {
      line(7,y,2+roll()*4,y,ochre[2+(y%2)]);
      line(248,y,250+roll()*4,y,ochre[2+(y%2)]);
    }
  }
});

// A working river survey. Contours, ridge hatching, a dotted route, registration
// folds, and a compass rose. The marks are deliberately broad enough for the desk.
tile(264,0,240,152,({dot,rect,oval,line,border})=>{
  const ink=0x694132, wash=0xb48a56, water=0x678f90;
  for (let y=3;y<149;y++) for (let x=3;x<237;x++) {
    const edge=Math.min(x-3,y-3,236-x,148-y);
    if (edge===0 && roll()<.2) continue;
    let c=edge<2?ochre[2]:roll()<.16?0xe4c58c:0xefd29b;
    if (x%58===0 || y===75) c=0xd2ac73;
    if (x%58===1 || y===76) c=0xffe8b1;
    dot(x,y,c);
  }
  border(9,8,222,136,ink); border(11,10,218,132,wash);
  for(let x=15;x<227;x+=6) line(x,9,x,x%12===3?13:11,ink);
  const bank = x => 77+20*Math.sin(x*.041)+5*Math.sin(x*.14)+.12*(x-100);
  for(let x=12;x<228;x++) {
    const y=bank(x), r=1.4+1.4*Math.sin(x*.13)+9*Math.max(0,1-Math.abs(x-162)/26);
    line(x,y-r-1,x,y+r+1,0x385760);
    line(x,y-r,x,y+r,water);
    if (roll()>.45) dot(x,y+roll()*r,0xb1c2a0);
    if (x%3===0) line(x,y+r+3,x-2,y+r+5,wash);
  }
  for (let y=16;y<64;y++) {
    const x = 110+Math.sin(y*.19)*5+(y-33)*.53;
    line(x,y,x+2,y,0x4a7774);
  }
  for (const [cx,cy] of [[39,36],[57,48],[81,35],[154,31],[195,56],[123,119],[91,113]]) {
    for(let i=0;i<10;i++) {
      const x=cx+roll()*24-12, y=cy+roll()*14-6, h=4+roll()*9;
      for(let j=0;j<h;j++) line(x-j*.69,y-h+j,x+j*.75,y-h+j,j%3?0xd0aa74:wash);
      line(x-h*.69,y,x,y-h,ink); line(x,y-h,x+h*.8,y,wash);
      for(let j=2;j<h;j+=3) line(x+j*.69,y-h+j,x+j*.1,y-h+j+2,ink);
    }
  }
  for(let i=0;i<26;i++) {
    const x=47+roll()*29,y=61+roll()*17;
    line(x,y-4,x-2,y,green[2]); line(x,y-4,x+2,y,green[3]);
  }
  for(let x=22;x<219;x++) {
    const y=118-.40*x+12*Math.sin(x*.051);
    if(x%6<4) rect(x,y,1,2,red[3]);
  }
  for(const x of [42,93,144,202]){
    const y=Math.round(118-.40*x+12*Math.sin(x*.051));
    oval(x,y,5,4,ochre[4]); border(x-3,y-2,7,5,ink); rect(x-1,y-4,3,5,red[2]);
    for(let i=0;i<7;i++) rect(x+6+i*2,y-5+roll(),1,roll()*2,ink);
  }
  for (let i=0;i<8;i++) {
    const a=i*tau/8, r=i%2?9:16;
    const u=202+r*Math.sin(a),v=116+r*Math.cos(a);
    line(202,116,u,v,ink);
    line(202-3*Math.cos(a),116+3*Math.sin(a),u,v,red[3]);
  }
  for(let i=0;i<80;i++) dot(202+12*Math.cos(i*tau/80),116+12*Math.sin(i*tau/80),ink);
  rect(20,126,35,2,ink);
  for(let i=0;i<=5;i++) rect(20+i*7,124,1,5,ink);
});

// Small oil of the valley over the mantel.
tile(0,160,144,80,({dot,rect,line,oval,border})=>{
  const sky=[0x51698a,0x7896a3,0xa6bdba,0xd1ccb0,0xeeca92,0xf0b774];
  for(let y=0;y<80;y++) rect(0,y,144,1,sky[Math.min(5,Math.floor(y/8))]);
  oval(95,30,6,6,0xffe4a8);
  for(let i=0;i<42;i++) oval(roll()*144,7+roll()*20,3+roll()*14,1,roll()>.5?0xe4d2af:0xc4b5a2);
  for(let x=0;x<144;x++) {
    const ridge=36+Math.sin(x*.085)*4+Math.cos(x*.16)*3+roll()*2;
    line(x,ridge,x,55,0x677485);
    line(x,43+Math.cos(x*.064)*5,x,61,0x3c575e);
    line(x,50,x,79,0x859d95);
    line(x,63-Math.sin(x*.063)*6,x,79,0x465936);
    line(x,64+x*.09,x,79,0x233b36);
    if(Math.abs(x-95)<8+roll()*4) line(x,52,x,54+roll()*2,ochre[4]);
  }
  for(const x of [43,48,56,60,67,71]) {
    rect(x,44,5,5,ochre[4]); rect(x-1,42,7,3,red[2]); rect(x+1,46,1,2,blue[0]);
  }
  rect(57,34,5,13,ochre[3]); line(59,23,57,34,blue[0]); line(59,23,61,34,blue[0]);
  for(const [x,y,r] of [[11,12,12],[27,34,8],[131,26,11],[116,47,7]]) {
    rect(x,y,2,65,0x30272b);
    for(let i=0;i<80;i++) {
      const h=roll()*45;
      oval(x+(roll()-.5)*r*2,y+h,2+roll()*5,2,green[(h<15?1:0)+(roll()>.42?1:0)]);
    }
  }
  for(let i=0;i<115;i++) rect(roll()*144,63+roll()*17,1+roll()*4,1,roll()>.4?green[2]:ochre[2]);
  for(let i=0;i<5;i++) border(i,i,144-i*2,80-i*2,brass[[0,3,5,2,0][i]]);
});

// Tied sage, lavender and strings of peppers. Paint roots and ties last.
for (let n=0;n<3;n++) tile(152+40*n,160,40,72,({dot,rect,line,oval})=>{
  for(let i=0;i<20;i++) {
    const x=7+roll()*25,y=39+roll()*23;
    line(19,8,x,y,green[1+i%3]);
    for(let j=0;j<5;j++) {
      const t=.35+.13*j, u=19+(x-19)*t,v=8+(y-8)*t,side=j%2?1:-1;
      const c=n===2 && j>1?red:green;
      const a=i<8?1:2+i%2;
      line(u,v,u+side*4,v+7,c[a-1]);
      line(u,v,u+side*6,v+5,c[a+1]);
      line(u+side,v,u+side*6,v+7,c[a]);
    }
    if(n===1) for(let j=0;j<6;j++) oval(x+j%2*2,y+j,1,2,[0x514362,0x827497,0xb497bb][i%3]);
    if(n===2) { oval(x,y,2,5,red[2+i%2]); line(x,y+4,x-2,y+7,red[3]); dot(x+1,y-2,red[5]); }
  }
  line(20,1,20,16,ochre[1]); line(22,1,22,14,ochre[2]);
  rect(16,13,9,3,ochre[1]); line(16,15,24,13,ochre[4]);
});

// Earthenware in profile, seen against the back of a shelf. Turned shoulders
// share one dark side and one long reflected window.
for (let n=0;n<4;n++) tile(280+n*32,160,32,64,({line,oval,rect})=>{
  const inks=[
    [0x33313a,0x714330,0xa35b38,0xc17d46,0xdeab69,0xfcd29a],
    [0x232b31,0x24423e,0x2f615c,0x467b72,0x80aa91,0xc3d3ae],
    [0x343348,0x726158,0x9b8364,0xc7b38e,0xe6d4ac,0xffeed5],
    [0x232537,0x273948,0x365669,0x528199,0x81acae,0xc9e0c9],
  ][n];
  const bottle=n%2, neck=bottle?4:9, top=bottle?4:19;
  for(let y=top;y<=62;y++){
    const shoulder=Math.min(1,Math.max(0,(y-25)/10));
    const belly=1-Math.pow((y-42)/24,2);
    const r=Math.round(neck+(13-neck)*shoulder+(bottle?-2:1)*shoulder-(1-belly)*5*shoulder)+(y-top<4?1:0);
    for(let i=-r;i<=r;i++){
      const side=i/r;
      let tone=side<-.84?1:side<-.28?2:side<.18?3:side<.55?4:side<.66?5:side<.85?3:1;
      if (y===top || y===top+3 || y===61) tone=1;
      if (y>54) tone=Math.max(0,tone-1);
      const band=y===37 || y===47 || (n===2 && Math.abs(42-y)<2 && i%5<2);
      line(16+i,y,16+i,y,band?blue[1+Math.floor(tone/2)]:inks[tone]);
    }
  }
  if(bottle) rect(13,1,7,4,ochre[2]);
  else oval(16,top,8,1,inks[0]);
});

tile(408,160,48,80,({dot,line})=>{
  for(let y=4;y<78;y++) {
    const x=39-y*.42-Math.sin(y*.05)*3;
    const h=Math.sin(Math.PI*Math.min(1,(y-4)/51));
    if (y<54) {
      const nick = y%13===6 ? .56 : 1;
      for(let i=0;i<2;i++){
        line(x,y+i,x-13*h*nick,y+5*h*nick+i,ochre[3+(y%4===2)]);
        line(x,y+i,x+9*h*nick,y+10*h*nick+i,y%3?0xe9deba:0xc7b595);
      }
    }
    dot(x,y,0x57412f); dot(x+1,y,0xffffda);
  }
});

// A gathered linen drop with a woven stripe above the hem.
tile(0,248,48,144,({dot})=>{
  const dyes=[0x51313a,0x773536,0x904239,0xae5e47,0xc77d53,0xe4ab77];
  for(let y=2;y<142;y++){
    const tie=Math.max(0,1-Math.abs(86-y)/(y<86?79:58));
    const width=41-tie*26, left=4+tie*22;
    for(let i=0;i<width;i++) {
      const x=left+i, q=i/width;
      const a=q*tau*4 + .5*Math.sin(q*17+y*.084);
      const bottom=y+Math.round(2*Math.cos(a)*Math.max(0,y-132)/10);
      const tone=Math.floor(2.5+1.7*Math.cos(a)+.38*Math.sin(a*2)+roll()*.7);
      const gold=(y>83&&y<88)||y===8||y===129||y===136;
      dot(x,bottom,gold?ochre[tone]:dyes[tone]);
      if (y>=132) dot(x,bottom+1,dyes[tone]);
    }
  }
});

// Pin holes, scribbled columns and a small red seal.
tile(56,248,64,80,({dot,rect,line,oval,border})=>{
  rect(3,2,58,76,ochre[4]); border(3,2,58,76,ochre[2]);
  rect(8,10,28,3,ochre[1]); line(8,16,56,16,red[2]);
  for (let i=0;i<7;i++) {
    const y=22+i*6;
    for (let x=9;x<48-i%3*5;x++) if(roll()>.25) line(x,y,x,y-roll()*2,ochre[1]);
    rect(49,y-2,5,2,ochre[2]);
  }
  oval(46,66,5,5,red[2]); oval(45,65,3,3,red[3]); dot(46,64,red[5]);
  oval(32,4,2,2,brass[1]);
});

tile(128,248,64,48,({border,rect,oval,line})=>{
  rect(0,0,64,48,red[1]); border(1,1,62,46,red[3]); border(4,4,56,40,brass[3]);
  border(6,6,52,36,brass[2]); rect(0,0,5,48,red[0]);
  for(let i=0;i<8;i++) {
    const a=i*tau/8;
    line(32,24,32+12*Math.cos(a),24+12*Math.sin(a),brass[4]);
  }
  oval(32,24,6,6,brass[3]); oval(32,24,4,4,red[1]);
  for(const x of [9,54]) for(const y of [10,37]) rect(x,y,3,3,brass[3]);
});

tile(200,248,112,64,({dot})=>{
  for (let x=0;x<112;x++) for(let y=0;y<64;y++) {
    const fold=Math.cos(x*.32)+Math.sin(y*.44);
    const hem=x%16<2||y%16<2;
    const palette=hem?ochre:(x%16<7)!==(y%16<7)?red:blue;
    dot(x,y,palette[2+Math.round(.63*fold)]);
  }
});

tile(320,248,52,52,({oval,line})=>{
  for(const [r,c] of [[25,blue[0]],[24,ochre[5]],[22,blue[2]],[20,ochre[5]],[16,blue[3]],[15,0xd3c29f],[13,0xf6e5bd]]) oval(26,26,r,r,c);
  for(let i=0;i<12;i++) {
    const a=i*tau/12;
    oval(26+Math.cos(a)*18,26+Math.sin(a)*18,1,1,blue[2]);
    line(26,26,26+Math.cos(a)*8,26+Math.sin(a)*8,blue[2]);
  }
});

tile(376,248,60,92,({oval,rect,line})=>{
  rect(27,3,6,38,blue[0]); rect(28,4,2,30,blue[3]);
  oval(30,5,4,4,blue[0]); oval(30,5,2,2,ochre[2]);
  for(const [x,y,r,c] of [[30,63,27,0x49262a],[30,61,26,0xb36637],[32,59,23,0xd08b45],[29,64,20,0xae572c],[27,64,16,0x8c3f28]]) oval(x,y,r,r,c);
  for(let i=0;i<50;i++) {
    const a=4.6+roll()*1.8;
    const x=30+22*Math.cos(a),y=62+22*Math.sin(a);
    line(x,y,x+roll()*3,y,brass[3+i%3]);
  }
});

tile(440,248,24,92,({rect,oval,line})=>{
  rect(10,2,4,70,blue[0]); rect(10,4,1,65,blue[3]);
  oval(12,77,10,13,blue[0]); oval(13,76,8,10,blue[2]);
  oval(14,74,7,8,blue[1]); line(11,82,16,80,blue[4]);
});


// A few dried heads kept in a vase on the chimney shelf.
tile(56,336,96,88,({line,oval,dot})=>{
  for (let i=0;i<14;i++) {
    const x=8+roll()*80,y=8+roll()*39;
    line(48,86,x,y,green[1]); line(49,86,x+1,y,green[3]);
    for(let j=0;j<6;j++){
      const t=j/6, u=x+(48-x)*t, v=y+(86-y)*t, side=j%2?-1:1;
      line(u,v,u+side*11,v-6,green[2+i%2]); line(u+1,v,u+side*8,v-4,green[4]);
    }
    if(i%3!==2) {
      oval(x,y,5,4,red[1]); oval(x+1,y-2,4,3,red[2+i%2]); dot(x,y-3,red[5]);
    }
  }
});

// Lettering and tooling rest on the edges of the solid book spines.
tile(160,344,144,48,({rect,line})=>{
  for(let i=0;i<12;i++){
    const x=i*12;
    for(const y of [4,7,35,42]) line(x+1,y,x+10,y,brass[i%2+2]);
    rect(x+1,12,10,12,i%3?red[0]:blue[1]);
    for(let j=0;j<3;j++) rect(x+3,15+j*3,4+roll()*3,1,ochre[3]);
    line(x,0,x,47,0x241526);
    line(x+10,0,x+10,47,ochre[2]);
  }
});

// Worn brass escutcheon.
tile(320,312,48,32,({oval,rect})=>{
  oval(24,16,22,10,brass[0]); oval(24,15,21,9,brass[2]);
  oval(24,14,19,8,brass[3]); oval(24,16,17,7,brass[1]);
  for(const x of [9,39]) rect(x,14,2,2,brass[4]);
  oval(24,15,5,4,brass[0]); oval(23,14,3,3,brass[5]);
});

// A low, burning wick.
tile(464,160,40,80,({oval,line})=>{
  for(let i=0;i<68;i++) {
    const r=11*Math.sin(Math.PI*i/68)**.78*(.4+i/63);
    const x=20-5*Math.sin(i/12);
    line(x-r,i+5,x+r,i+5,0xff7625);
    line(x-r*.73,i+5,x+r*.73,i+5,0xffc44a);
  }
  oval(24,52,6,17,0xfff7a4);
});

// The cut page edges between the boards of a bound book.
tile(376,352,72,12,({rect})=>{
  rect(0,0,72,12,red[0]);
  for(let y=2;y<10;y++) rect(2,y,68,1,ochre[y%3===1?3:4]);
  for(const x of [3,7,64,68]) rect(x,0,1,12,brass[2]);
});

// Eight poses of the same burning logs. Hold the core inside each tongue.
for (let frame=0;frame<8;frame++) tile(frame*64,432,64,80,({line,dot})=>{
  const a=frame*tau/8;
  const fire=[0x9e2717,0xe94910,0xfc881b,0xffc045,0xffefa0];
  for(let i=0;i<9;i++) {
    const phase=i*3.7+a, root=3+i*7;
    const height=[23,41,27,52,40,24,60,32,18][i] + 8*Math.sin(phase) + 4*Math.sin(a*2-i);
    for (let y=0;y<height;y++) {
      const t=y/height;
      const x=root+(32-root)*t*.22 + 4*t*Math.sin(phase-y*.13) + 5*t*t*Math.sin(phase);
      const width=(6+2*Math.sin(phase*2-t*12))*(1-t)**.87;
      for(let layer=0;layer<5;layer++) {
        const r=width*(1-.16*layer)-2*t*layer;
        if (r>0) line(x-r,76-y,x+r,76-y,fire[layer]);
      }
    }
  }
  for(let i=0;i<9;i++){
    const x=10+i*5+3*Math.cos(i+a), y=65-(frame*7+i*19)%56;
    dot(x,y,fire[3]); dot(x,y-1,fire[2]);
  }
});

// Two leaves for the Court of Hours, in the gap above the fire strip.
// Draw last so the existing runner, maps and textiles keep their seeds.
tile(312,366,128,64,({dot,line,rect,border,oval})=>{
  rect(0,0,128,64,ochre[4]);
  rect(2,2,124,60,blue[0]);
  border(3,3,122,58,brass[3]);
  const ring=(cx,cy,rx,ry,c)=>{
    for(let i=0;i<192;i++) dot(cx+rx*Math.cos(tau*i/192),cy+ry*Math.sin(tau*i/192),c);
  };
  for(const cx of [34,93]){
    oval(cx,32,26,26,blue[1]);
    for(let i=0;i<12;i++){
      const a=i*tau/12;
      line(cx,32,cx+24*Math.cos(a),32+24*Math.sin(a),blue[2]);
      line(cx+24*Math.cos(a),32+24*Math.sin(a),cx+27*Math.cos(a),32+27*Math.sin(a),brass[4]);
    }
    for(const r of [9,18,24,26])ring(cx,32,r,r,r>20?ochre[3]:blue[3]);
    ring(cx,32,12,24,blue[3]);
    ring(cx,32,24,10,blue[3]);
    for(let i=0;i<64;i++){
      const a=roll()*tau,r=23*Math.sqrt(roll());
      dot(cx+Math.cos(a)*r,32+Math.sin(a)*r,ochre[4]);
    }
    const stars=cx<64 ? [[-18,5],[-15,-7],[-7,-6],[-3,1],[10,7],[15,2],[18,-8]]
      : [[-17,1],[-10,9],[-6,-4],[4,-13],[14,-8],[8,1],[12,12]];
    for(const [i,[x,y]] of stars.entries()){
      if(i)line(cx+stars[i-1][0],32+stars[i-1][1],cx+x,32+y,brass[3]);
      line(cx+x-1,32+y,cx+x+1,32+y,brass[5]);
      line(cx+x,31+y,cx+x,33+y,brass[5]);
    }
  }
  for(const x of [7,64,120]) for(const y of [7,56]){
    oval(x,y,3,3,brass[3]); oval(x,y,2,2,ochre[5]); dot(x,y,red[2]);
  }
});

// A pair of facing pages, with cypresses, birds and a flowering border.
tile(444,366,64,60,({dot,line,border,rect,oval})=>{
  rect(0,0,64,60,red[0]);
  for(const x of [1,33]){
    rect(x,1,30,58,ochre[4]); border(x+2,3,26,54,red[2]);
    rect(x+4,5,22,50,blue[1]); border(x+6,8,18,44,brass[3]);
    for(let i=0;i<6;i++){
      const y=13+i*7;
      oval(x+6,y,2,2,red[3]); oval(x+23,y,2,2,red[3]);
      dot(x+6,y,brass[4]); dot(x+23,y,brass[4]);
    }
    oval(x+15,32,7,15,ochre[4]); oval(x+15,41,5,4,green[3]);
    const tx=x+(x<32?12:17);
    line(tx,43,tx,22,red[0]);
    for(let i=0;i<13;i++){
      const w=Math.min(3,Math.ceil(i/4));
      line(tx-w,21+i,tx+w,21+i,green[1]);
      dot(tx-1,21+i,green[3]);
    }
    for(const y of [17,36]){
      const j=tx+(x<32?6:-5);
      line(j-3,y-1,j,y+1,red[2]); line(j,y+1,j+2,y-2,red[2]);
    }
  }
});

// Reedbank. A small ink painting on a silk hanging and a low canal view
// above the stove. Use the remaining atlas spaces, after the older rolls.
tile(466,244,46,96,({rect,oval,line,dot,border})=>{
  rect(1,1,44,94,blue[2]);rect(4,9,38,76,ochre[5]);
  border(3,8,40,78,ochre[3]);
  oval(31,23,5,5,red[3]);
  for(let i=0;i<3;i++){
    const x=8+10*i, y=16+12*i;
    line(x+6,81,x,y,green[1]);
    line(x+7,81,x+1,y,green[3]);
    for(let k=0;k<4;k++){
      const u=x+5-k,v=71-k*11;
      if(v<y+4)break;
      const s=k%2===0?-1:1;
      line(u,v,u+s*7,v-7,green[1]);
      for(let j=0;j<3;j++){
        const a=u+s*(2+2*j),b=v-3-2*j;
        line(a,b,a+s*5,b-4+j*3,green[2]);
        line(a,b+1,a+s*4,b-3+j*3,green[1]);
      }
    }
  }
  rect(34,75,5,5,red[3]); dot(36,76,ochre[5]);
});
tile(198,312,116,30,({rect,line,oval})=>{
  rect(0,0,116,30,ochre[5]);
  for(let x=0;x<116;x++){
    const y=8+3*Math.sin(x*.14)+2*Math.cos(x*.31);
    line(x,y,x,19,blue[5]);line(x,20,x,29,blue[4]);
    const k=(x-56)/16;
    if(Math.abs(k)<=1)line(x,18-6*Math.sqrt(1-k*k),x,21-6*Math.sqrt(1-k*k),blue[1]);
  }
  for(const x of [4,14,27,77,89,99]){
    const h=4+Math.floor(roll()*6);
    rect(x,20-h,11,h,ochre[5]);rect(x+4,22-h,2,h-2,blue[1]);
    line(x-2,21-h,x+4,17-h,blue[1]);line(x+4,17-h,x+12,21-h,blue[1]);
    line(x,21-h,x+11,21-h,blue[1]);rect(x,19,12,2,blue[2]);
  }
  for(let i=0;i<32;i++)rect(roll()*112,21+roll()*8,2+roll()*6,1,blue[3]);
  oval(48,24,8,1,blue[0]);rect(46,22,6,2,red[1]);
});
// Abacus, a stamped waybill and a sample of indigo cloth.
tile(130,298,64,40,({rect,oval,border})=>{
  rect(0,0,64,40,ochre[0]);border(1,1,62,38,ochre[2]);
  for(let i=0;i<10;i++){
    const x=5+i*6;
    rect(x,3,1,34,ochre[3]);
    for(let b=0;b<7;b++){
      const y=b<2?5+b*3+i%2*3:17+(b-2)*3+(b-2<i%6?0:6);
      oval(x,y,2,1,red[2]);rect(x-1,y-1,3,1,ochre[3]);
    }
  }
  rect(1,13,62,2,ochre[2]);
});
tile(162,394,68,34,({rect,border})=>{
  rect(0,0,68,34,ochre[5]);border(2,2,64,30,red[2]);
  for(let x=11;x<63;x+=6){
    rect(x,3,1,28,ochre[3]);
    for(let y=5;y<19+roll()*10;y+=4)rect(x+2,y,1+roll()*2,2,blue[1]);
  }
  rect(5,21,8,7,red[3]);border(6,22,5,5,ochre[4]);
});
tile(236,394,68,34,({dot})=>{
  for(let y=0;y<34;y++)for(let x=0;x<68;x++){
    const d=Math.abs(x%12-6)+Math.abs(y%12-6);
    dot(x,y,y<2 || y>=32 || d===3 ? blue[5] : blue[1+(roll()<.16)]);
  }
});

// Keep the original 512-square palette independent of the dyers' swatches.
// Narrow changes in tone across a warp and between rows of weft.
weave(tile,roll);
for(let y=0;y<512;y++) {
  const row = roll();
  for(let x=512;x<1024;x++){
    const i=(x+y*1024)*4;
    if(!pixels[i+3])continue;
    const thread = .92 + .055*(x%2) + .07*row + .10*(roll()-.5);
    for(let j=0;j<3;j++)pixels[i+j]=Math.min(255,Math.round(thread*pixels[i+j]));
  }
}
strand(tile,roll);
railway(tile,roll);
const raw={width:1024,height:1024,channels:4};
async function swatches(left,top=0){
  return sharp(pixels,{raw}).extract({left,top,width:512,height:512})
    .png({palette:true,dither:0,colours:256}).toBuffer();
}
// Quantise the Orchard paintings separately so the Strand keeps its dyes.
const sheets=await Promise.all([swatches(0),swatches(512),swatches(0,512),swatches(512,512)]);
pixels.fill(0);
orchard(tile,roll);
const orchardSheet=await swatches(0,512);
const path = new URL('../../content/textures/cottage-room.png', import.meta.url);
await sharp(sheets[0]).ensureAlpha().extend({right:512,bottom:512,background:'#00000000'})
  .composite([{input:sheets[1],left:512,top:0}, {input:sheets[2],left:0,top:512},
    {input:sheets[3],left:512,top:512}, {input:orchardSheet,left:0,top:512}])
  .png().toFile(fileURLToPath(path));
