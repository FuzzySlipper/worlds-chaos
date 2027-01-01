// Enamel board lettering. Each column of five-bit rows has a one-pixel bearing.
const letters = {
  A:[14,17,17,31,17,17,17], B:[30,17,17,30,17,17,30], C:[15,16,16,16,16,16,15],
  D:[30,17,17,17,17,17,30], E:[31,16,16,30,16,16,31], F:[31,16,16,30,16,16,16],
  G:[15,16,16,23,17,17,15], H:[17,17,17,31,17,17,17], I:[14,4,4,4,4,4,14],
  K:[17,18,20,24,20,18,17], L:[16,16,16,16,16,16,31], M:[17,27,21,21,17,17,17],
  N:[17,25,25,21,19,19,17], O:[14,17,17,17,17,17,14], P:[30,17,17,30,16,16,16],
  R:[30,17,17,30,20,18,17], S:[15,16,16,14,1,1,30], T:[31,4,4,4,4,4,4],
  U:[17,17,17,17,17,17,14], V:[17,17,17,17,17,10,4], W:[17,17,17,21,21,27,17],
  Y:[17,17,10,4,4,4,4], '0':[14,17,19,21,25,17,14], '1':[4,12,4,4,4,4,14],
  '2':[14,17,1,6,8,16,31], '3':[30,1,1,14,1,1,30], '4':[2,6,10,18,31,2,2],
  '5':[31,16,16,30,1,1,30], '6':[14,16,16,30,17,17,14], '7':[31,1,2,4,8,8,8],
  '8':[14,17,17,14,17,17,14], '9':[14,17,17,15,1,1,14], '.':[0,0,0,0,0,6,6]
};
export function letter(rect,word,x,y,size,ink){
  for(const ch of word){
    letters[ch]?.forEach((row,i)=>{
      for(let bit=0;bit<5;bit++)if(row & (16>>bit))rect(x+size*bit,y+size*i,size,size,ink);
    });
    x+=6*size;
  }
}
export function railway(tile,roll){
  const pine=0x153234,blue=0x233348,gold=0xd09752,paper=0xf9dfac,ox=0x772c2b;
  tile(512,512,256,160,({rect,border,line})=>{
    rect(0,0,256,160,pine);
    for(let i=0;i<5;i++){
      const y=39+22*i;
      rect(5,y,246,21,i%2?0x254240:pine);
      line(5,y-3,250,y-3,gold);
      letter(rect,['NORTHBANK','REDGATE','WINTER PORTE','REEDBANK','ORCHARD CROSS'][i],12,y+3,2,paper);
      letter(rect,['06.40','08.10','10.55','12.20','16.00'][i],183,y+3,2,gold);
    }
    rect(173,36,1,111,gold);
    letter(rect,'DEPARTURES',38,9,3,paper);
    for(const i of [2,5])border(i,i,256-2*i,160-2*i,gold);
  });
  for(const [y,text,ink] of [[512,'TICKETS',ox],[560,'TELEGRAPH',pine],[608,'IN BOND',blue],[656,'WORKS  7',ox]]){
    tile(776,y,240,40,({rect,border,oval})=>{
      rect(0,0,240,40,ink);border(2,2,236,36,gold);
      letter(rect,text,122-text.length*12,6,4,paper);
      for(const x of [9,230])oval(x,20,2,2,gold);
    });
  }

  // A travel print from the station, pinned above the mess stove.
  tile(512,680,208,168,({rect,line,oval,dot,border})=>{
    rect(0,0,208,168,paper);
    rect(5,5,198,128,0xd7885b);
    oval(145,48,25,25,0xffdf91);
    for(let x=5;x<203;x++){
      for(let j=0;j<2;j++){
        const ridge=57+20*j+16*Math.sin(x*.038+j)+8*Math.abs(Math.sin(x*.12))+roll()*3;
        line(x,ridge,x,132,j?0x455861:0x926156);
        if(!j&&ridge<53)line(x,ridge,x,ridge+roll()*7,paper);
      }
    }
    rect(5,84,198,6,blue);
    for(let x=5;x<203;x++){
      let dx=(x-5)%40-20;
      line(x,90,x,Math.min(132,115-Math.sqrt(Math.max(0,324-dx*dx))+(Math.abs(dx)>17?18:0)),pine);
    }
    for(let x=18;x<=185;x+=32){
      rect(x,71,29,12,blue);
      for(let j=2;j<27;j+=5)rect(x+j,74,3,4,gold);
    }
    rect(147,65,14,17,pine);rect(151,68,6,5,paper);rect(160,71,31,12,pine);
    rect(177,60,6,14,pine);rect(175,59,10,3,pine);
    for(let k=0;k<21;k++)oval(180-k*6,55-1.45*k+Math.sin(k*.7)*3,4+k*.45,4+k*.33,paper);
    for(let x=5;x<203;x++)line(x,Math.min(132,101+Math.min(x,208-x)*.52+roll()*10),x,132,blue);
    letter(rect,'RAILWAY CUT',8,139,3,ox);border(1,1,206,166,ox);
  });

  // Section through the press, with the crank at the top of its stroke.
  tile(728,704,280,152,({rect,line,border,oval})=>{
    rect(0,0,280,152,0x24405a);border(2,2,276,148,paper);
    for(let x=10;x<274;x+=10)line(x,4,x,147,0x334f69);
    for(let y=10;y<148;y+=10)line(4,y,275,y,0x334f69);
    for(const x of [77,208]){
      border(x-53,126,106,8,paper);
      border(x-44,22,88,103,paper);
      border(x-37,29,74,96,paper);
      for(let i=0;i<2;i++)oval(x,57,33-i,33-i,i?blue:paper);
      for(let j=0;j<8;j++)line(x,57,x+31*Math.sin(j*.785),57+31*Math.cos(j*.785),paper);
      oval(x,57,10,10,paper);oval(x,57,8,8,blue);
      border(x-5,49,10,48,paper);border(x-22,97,44,10,paper);
      line(x-49,16,x+49,16,gold);line(x-49,9,x-49,140,gold);
    }
    letter(rect,'07',255,135,1,paper);
  });
  for(let i=0;i<2;i++)tile(512+i*148,864,144,156,({dot})=>{
    for(let y=0;y<156;y++)for(let x=0;x<144;x++){
      const stripe=t=>t%36<9?1:t%36===12?2:0;
      const u=stripe(x),v=stripe(y);
      const c=u===2||v===2?(i?0xe1b77e:0xe5d9aa):u&&v?pine:u||v?blue:(i?ox:0x376265);
      dot(x,y,(x+y)%3===0?c+0x080806:c);
    }
  });
  tile(820,864,176,96,({border,rect})=>{
    rect(0,0,176,96,paper);border(3,3,170,90,blue);
    letter(rect,'NORTHBANK',10,14,3,blue);
    letter(rect,'NO  704',17,52,3,ox);
    for(let i=0;i<5;i++)rect(145,50+i*5,20,2,blue);
  });
}
