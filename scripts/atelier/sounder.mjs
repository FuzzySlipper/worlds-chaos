// Two short original impacts for the telegraph lever. The return hits
// the higher brass stop. A second, quieter contact excites the wood base.
import {writeFileSync,unlinkSync} from 'node:fs';
import {execFileSync} from 'node:child_process';
import {fileURLToPath} from 'node:url';
let seed=1487;
for(const down of [true,false]){
  const samples=Buffer.alloc(4800*2);
  for(let i=0;i<4800;i++){
    const t=i/48000;
    const noise=((seed=Math.imul(seed,1664525)+1013904223>>>0)/2147483648)-1;
    const ring=(hz,decay)=>Math.sin(2*Math.PI*t*hz)*Math.exp(-decay*t);
    const contact=.4*noise*Math.exp(-1100*t)+.21*ring(down?1380:2370,173)
        +.15*ring(down?3640:4250,220)+.12*ring(down?690:940,114);
    const base=t<.003?0:.23*ring(274,86)+.10*ring(479,117)+.14*noise*Math.exp(-470*(t-.003));
    samples.writeInt16LE(Math.round(30000*(contact+base)*(down?1:.82)),2*i);
  }
  const dest=new URL('../../src/Chaos/Voxels/Audio/wire-'+(down?'down':'up')+'.ogg',import.meta.url);
  const raw=fileURLToPath(dest)+'.pcm';
  writeFileSync(raw,samples);
  execFileSync('ffmpeg',['-loglevel','error','-y','-f','s16le','-ar','48000','-ac','1','-i',raw,'-c:a','libvorbis','-q:a','7',fileURLToPath(dest)]);
  unlinkSync(raw);
}
