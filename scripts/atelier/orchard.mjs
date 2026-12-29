// Small paintings in the open spaces between the Strand swatches.
// Looking over the mill leat towards the roofs on the other bank.
export function orchard(tile,roll) {
  const paper=0xf2deaf, honey=0xd49b50, clay=0xa84c33, ink=0x382b28;
  tile(256,870,246,148,({rect,line,dot,oval,border})=>{
    for(let y=0;y<148;y++){
      const sky=[0x617996,0x849da7,0xb3bfae,0xf1ca91,0xe7b974];
      line(0,y,245,y,sky[Math.min(4,y>>4)]);
    }
    oval(153,55,14,14,0xffdf9f);
    for(let i=0;i<46;i++){
      const x=roll()*220,y=roll()*35+14;
      line(x,y,x+roll()*48,y,y<26?0xbfc5b6:0xf4d69a);
    }
    for(let x=0;x<246;x++){
      const y=61+13*Math.sin(x*.04+2)+3*Math.sin(x*.13)+roll()*4;
      line(x,y,x,92,0x617579);
      line(x,78+5*Math.sin(x*.05)-roll()*9,x,115,0x334e46);
      line(x,92+4*Math.sin(x*.08),x,114,0x8a913f);
      line(x,110,x,147,0x497477);
    }
    function house(x,y,w,h){
      rect(x,y-h,w,h,0xe7bd82);rect(x,y-h,6,h,0x986349);
      rect(x+8,y-h-15,4,14,ink);
      for(let j=0;j<=11;j++)line(x+j-3,y-h-j,x+w+2-j,y-h-j,j<3?0x6d3731:clay);
      for(let j=5;j<w-2;j+=7)rect(x+j,y-9,3,6,ink);
      if(h>19)rect(x,y-17,w,2,ink);
    }
    house(41,91,28,16);house(73,92,20,18);house(161,88,25,15);house(191,95,30,21);
    house(106,105,43,30);
    oval(144,99,14,14,ink);oval(144,99,11,11,0xbe8343);oval(144,99,9,9,0x4b4c3b);
    for(let a=0;a<8;a++)line(144,99,144+10*Math.cos(a*.785),99+10*Math.sin(a*.785),honey);
    for(let i=0;i<350;i++){
      const x=roll()*240,y=112+roll()*35;
      line(x,y,x+roll()*14,y,x>104&&x<159&&roll()<.7?honey:roll()<.5?0x77938d:0x285354);
    }
    for(const side of [-1,1]){
      const edge=side>0?0:245;
      for(let i=0;i<112;i++){
        const x=edge+side*i;
        line(x,88+i*.54+roll()*6,x,147,0x193d35);
      }
      const x=edge+side*28;
      for(let i=0;i<10;i++)line(x+i,117,x+side*12+i,38,ink);
      for(let i=0;i<135;i++){
        const u=x+side*12+roll()*95-48,v=roll()*56+3;
        oval(u,v,8,6,roll()<.4?0x2a4932:0x173630);
        oval(u,v-4,7,3,roll()<.28?0x9a9c42:0x536934);
        if(roll()<.34)oval(u,v+2,2,2,0xc54f29);
      }
    }
    for(const i of [1,3])border(i,i,246-2*i,148-2*i,i===1?ink:honey);
  });

  // Toll board with wheeled traffic, pack animals and foot passengers.
  tile(404,516,104,116,({rect,border,line,oval})=>{
    rect(0,0,104,116,0x173c38);border(2,2,100,112,honey);border(5,5,94,106,honey);
    for(let j=0;j<4;j++)rect(10,11+j*31,84,1,honey);
    for(let j=0;j<3;j++)for(let i=0;i<[4,2,1][j];i++){
      oval(65+i*7,26+j*31,2,3,honey);rect(64+i*7,25+j*31,1,2,paper);
    }
    for(const x of [20,43]){oval(x,34,5,5,paper);oval(x,34,3,3,ink);}
    rect(15,21,33,10,paper);line(42,31,56,28,paper);rect(17,24,29,2,clay);
    rect(19,52,21,9,paper);rect(35,46,5,12,paper);rect(36,47,10,4,paper);
    for(const x of [20,25,33,38])rect(x,60,2,8,paper);
    line(19,53,14,61,paper);oval(31,82,3,3,paper);rect(28,86,6,9,paper);
    line(30,93,24,100,paper);line(32,93,38,100,paper);line(41,82,39,100,paper);line(31,90,41,87,paper);
  });

  tile(260,746,98,116,({rect,line,border,oval})=>{
    rect(0,0,98,116,paper);border(2,2,94,112,honey);
    for(const x of [6,53]){
      for(let j=0;j<15;j++)for(let k=0;k<36;k++)
        if(roll()>.21)rect(x+k,9+j*6,1,1+roll(),j%6?ink:clay);
      rect(x,98,38,2,honey);
    }
    rect(47,0,4,116,0xc5a679);
    rect(8,9,34,28,0x264356);oval(23,23,11,11,honey);oval(23,23,8,8,clay);
    for(let i=0;i<7;i++)line(23,23,23+10*Math.cos(i*.9),23+10*Math.sin(i*.9),paper);
    rect(58,64,30,18,0x526c53);rect(70,69,6,12,paper);oval(73,70,6,4,honey);
  });

  for(let j=0;j<2;j++)tile(452,644+110*j,56,106,({line,oval,rect})=>{
    line(28,0,28,22,ink);
    for(let k=0;k<22;k++){
      const x=6+roll()*44,y=54+roll()*48;
      line(28,15,x,y,0x526537);
      for(let a=0;a<8;a++){
        const u=x+(28-x)*a*.045,v=y-(y-15)*a*.045;
        oval(u,v,2,3,roll()<.38?(j?0xf1b644:0xb4a0cb):(j?0xb84727:0x655577));
        line(u,v-13,u+(a%2?5:-5),v-7,roll()<.6?0x58703e:0x889451);
      }
    }
    rect(23,18,10,5,honey);rect(23,20,10,2,clay);
  });
}
