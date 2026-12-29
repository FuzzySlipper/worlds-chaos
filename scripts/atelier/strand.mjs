// Survey Strand. The four botanical plates are also loose specimens on
// the writing table. The same plant appears in simplified form on the quilt.
export function strand(tile, roll) {
  const ink=0x3d3831, ochre=0xae7c3f, paper=0xeedcb0, indigo=0x233953;
  function leaf(line,x,y,dx,dy,width,a,b){
    const s=width/Math.hypot(dx,dy);
    for(let i=0;i<40;i++){
      const t=i/40, h=Math.sin(t*Math.PI)*s, u=x+t*dx,v=y+t*dy;
      line(u,v,u+h*dy,v-h*dx,a);
      line(u,v,u-h*dy,v+h*dx,b);
    }
  }
  for(let n=0;n<4;n++)tile(n*100,512,96,124,({rect,dot,line,oval,border})=>{
    rect(0,0,96,124,paper);
    for(let k=0;k<410;k++)dot(roll()*96,roll()*124,0xdbc997);
    border(3,3,90,118,ochre);
    border(5,5,86,114,0xc7a569);
    for(let k=0;k<39;k++)if(roll()<.78)rect(27+k,114,1,1+roll()*2,ink);
    for(let k=0;k<=n;k++)rect(79-3*k,10,1,4,ink);
    const blade=(x,y,dx,dy,w)=>leaf(line,x,y,dx,dy,w,0x2b4d40,0x77904a);
    if(n===0 || n===2){
      for(let i=0;i<3;i++) {
        const dx=(i-1)*34,dy=i===1?-88:-62;
        for(let j=0;j<13;j++){
          const t=.21+j*.055,h=10*Math.sin(.5+t*2.8);
          for(const d of [-1,1]) blade(47+t*dx,105+t*dy,dx*.16+d*h,dy*.16+d*dx*.006*h,1.4+n*.65);
        }
        line(47,105,47+dx,105+dy,ink);
      }
    } else {
      for(let i=0;i<6;i++) {
        const side=i%2?1:-1;
        line(42,106,52,40,ink);
        blade(42+i*1.55,100-i*9,side*(23+6*Math.sin(i)),-12-i*2,5+i%3);
      }
      for(const [x,y,r] of n===1?[[53,36,22],[24,48,11]]:[[42,28,15],[60,45,14],[29,54,9]]){
        for(let j=0;j<6;j++){
          const a=j*Math.PI/3+.26;
          leaf(line,x,y,r*Math.cos(a),r*Math.sin(a),r*.35,n===1?0xa6342e:0x80405b,n===1?0xe77041:0xc46a71);
        }
        oval(x,y,4,4,0x863c24);
        oval(x-1,y-1,3,3,0xffc84c);
      }
    }
  });

  // Evening mail steamer on the river, framed by two near banks.
  tile(0,640,252,134,({line,rect,dot,oval,border})=>{
    for(let y=0;y<134;y++) line(0,y,251,y,[0x617f93,0x86a9b1,0xa3bfbe,0xe7c794,0xf9d992,0x6b949a,0x527d85,0x345a65,0x233f4c][Math.floor(y/15)]);
    for(let i=0;i<95;i++){
      const x=roll()*240,y=roll()*50;
      line(x,y,x+roll()*42,y,0xd3c8ab);
    }
    oval(154,53,13,13,0xffedad);
    for(let x=0;x<252;x++){
      const y=53+Math.sin(x*.068)*7+13*Math.sin(x*.018-1.5)+roll()*2;
      line(x,y,x,74,0x70878a);
      line(x,y+7,x,75,0x44646c);
      if(x<107||x>166) line(x,66+Math.sin(.11*x)*2+roll()*4,x,75,0x283f44);
    }
    for(let i=0;i<470;i++){
      const x=roll()*246,y=76+roll()*56;
      line(x,y,x+roll()*13,y,Math.abs(x-150)<16*roll()?0xf9d79d:roll()<.48?0x3c6973:0x83a4a0);
    }
    for(let k=0;k<22;k++)oval(115-2*k,62-1.5*k+Math.sin(k*.37)*3,3+k*.4,3+k*.17,0x6e7071);
    rect(112,59,6,18,ink);rect(112,62,6,3,ochre);
    rect(96,71,40,10,paper);rect(92,70,46,2,ink);
    for(let x=98;x<136;x+=5)rect(x,74,3,5,indigo);
    for(let i=0;i<7;i++)line(87+i,80+i,148-i*1.5,80+i,0x272632);
    rect(95,85,44,2,0xb34f2c);
    for(let x=0;x<252;x++){
      const z=Math.min(x*1.23,251-x);
      if(z<81)line(x,84+z*.54+roll()*6,x,134,0x142f33);
    }
    for(const [x,y,lean] of [[39,24,-16],[65,60,-12],[207,46,18],[222,19,21]]){
      for(let i=0;i<4;i++)line(x+i,y,x+lean+i,110,ink);
      for(let i=0;i<15;i++){
        const a=i*.42;
        leaf(line,x,y,Math.cos(a)*32,Math.sin(a)*19,2.8,0x193637,0x34563d);
      }
    }
    border(1,1,250,132,ochre);
  });

  // Enamel dial, turned brass surround.
  tile(262,640,96,96,({rect,line,oval})=>{
    rect(0,0,96,96,0x49352c);
    for(const [r,c] of [[47,ochre],[45,ink],[42,0xedba67],[40,paper],[36,ink],[35,paper]])oval(48,48,r,r,c);
    for(let i=0;i<60;i++){
      const a=i*Math.PI/30;
      const hand=(l,r)=>line(48+Math.cos(a)*l,48+Math.sin(a)*l,48+Math.cos(a)*r,48+Math.sin(a)*r,ink);
      hand(i%5?33:25,35);
      if(i===35||i===50)hand(-5,i===35?21:31);
    }
    oval(48,48,3,3,ink);
  });

  // Resist-dyed sprigs, pieced corners and alternating block impressions.
  tile(0,780,240,224,({line,rect,border,oval})=>{
    rect(0,0,240,224,indigo);
    for(let i=0;i<13;i++)border(i,i,240-2*i,224-2*i,[paper,ochre,indigo,0x3e696e][i%4]);
    for(let j=0;j<5;j++)for(let i=0;i<6;i++){
      const x=31+35*i,y=33+39*j,side=(i+j)%2?1:-1;
      line(x,y+16,x-side*3,y-9,paper);
      for(let k=0;k<4;k++)leaf(line,x-1,y+14-k*3,side*(k%2?13:-12),-10,2.5,0x65918b,0xa8c2a5);
      for(let a=0;a<6;a++)oval(x-3*side+6*Math.cos(a*1.047),y-8+6*Math.sin(a*1.047),3,3,side===1?0xc46a43:paper);
      oval(x-3*side,y-8,3,3,ochre);
    }
  });

  // Gathered gauze. Sparse holes in the hem let the bedposts show through.
  tile(372,640,76,224,({dot})=>{
    for(let y=0;y<224;y++){
      const w=17+Math.abs(y-134)*.38;
      for(let i=0;i<w;i++){
        if(y>211 && (i+y)%3===1)continue;
        const fold=Math.sin(i*25/w+.012*y)+.5*Math.sin(i*39/w);
        dot(i+9*Math.sin(y*.014),y,Math.abs(y-134)<4?ochre:fold<-.7?0x8c9287:fold<0?0xc7c2ab:fold<.7?0xdcd7bd:0xf5ead0);
      }
    }
  });
}
