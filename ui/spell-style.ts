// Fixed design coordinates fit as a unit, including the wheel's input sectors.
export const spellStyle = `
.coa-folio {
  --ink:#342517; --rust:#824526; --ochre:#9d703e; --gold:#e8c583; --sea:#173f40;
  position:fixed;inset:0;z-index:8;user-select:none;
  font:18px Georgia,'Times New Roman',serif;color:var(--ink);
  pointer-events:auto;isolation:isolate;
  background:radial-gradient(ellipse at 42% 38%,#141d2099,#090f13ea);
}
.coa-folio[hidden], .coa-folio [hidden] {display:none!important}
.coa-folio * {box-sizing:border-box}
.coa-folio button {font:inherit;color:inherit;border:0;background:none;cursor:pointer;padding:0}
.coa-folio button:disabled {cursor:default}
.coa-folio button:focus-visible {outline:2px solid #ffe2a7;outline-offset:3px}
.coa-folio .leaf button:focus-visible {outline-color:var(--sea)}
.coa-folio .desk {
  position:absolute;top:50%;left:50%;transform-origin:center;
  display:flex;align-items:center;justify-content:center;
  width:1250px;height:684px;gap:29px;
}
.coa-folio .tome {
  position:relative;display:flex;width:802px;height:566px;
  background:linear-gradient(90deg,#1c1711,#523221 1%,#764e32 2%,#39261b 48%,#1f130e 50%,#513423 53%,#734c30 98%,#3b2415 99%,#1c1410);
  padding:13px 15px 19px;
  border:1px solid #231613;border-radius:10px;
  box-shadow:0 4px #1e1410,0 6px #533723, 0 22px 34px #0009, inset 0 0 0 3px #6b4a30, inset 0 0 0 5px #3c2517,inset 0 0 0 6px #bc9048;
}
.coa-folio .leaf {
  width:50%;height:100%;position:relative;display:flex;flex-direction:column;
  align-items:stretch;padding:30px 37px 31px;isolation:isolate;
  background-color:#e1ca97;
  background-image:var(--fold),radial-gradient(ellipse at center,#f4e5bf 5%,#edd9aa 63%,#d0ae76 100%);
  box-shadow:0 1px #84673d,0 2px #cfb47d,0 3px #826037,0 5px #d0b27d,0 6px #95764a,0 7px #c1a06b,0 11px 8px #170b0680,inset 0 0 18px #8c5f2744;
}
.coa-folio .leaf::before {
  content:'';inset:0;position:absolute;pointer-events:none;z-index:-1;opacity:.21;mix-blend-mode:multiply;
  background:url("data:image/svg+xml,%3Csvg viewBox='0 0 160 160' width='160' height='160' xmlns='http://www.w3.org/2000/svg'%3E%3Cfilter id='p'%3E%3CfeTurbulence baseFrequency='.48' numOctaves='3' stitchTiles='stitch' type='fractalNoise'/%3E%3C/filter%3E%3Crect width='100%25' height='100%25' filter='url(%23p)' opacity='.86'/%3E%3C/svg%3E");
}
.coa-folio .leaf::after {content:'';position:absolute;inset:14px 16px;pointer-events:none;border:1px solid #98704094;outline:1px solid #a47f4e77;outline-offset:3px}
.coa-folio .index{
  --fold:linear-gradient(90deg,#6a461f25,#fff1c42b 4%,transparent 25%,transparent 80%,#8a5e3030 94%,#4627099e 100%);
  border-radius:4px 0 0 5px;padding-left:36px;padding-right:40px;
}
.coa-folio .detail{
  --fold:linear-gradient(90deg,#4b3011a8,#9b70352b 6%,transparent 17%,transparent 95%,#8757252c);
  border-radius:0 4px 5px 0;text-align:center;padding:24px 37px 29px 41px;
}
.coa-folio .ribbon {
  position:absolute;right:45px;top:-11px;width:28px;height:61px;
  background:linear-gradient(90deg,#641d14,#9f3620 15%,#852d1e 67%,#591c13);
  clip-path:polygon(0 0,100% 0,100% 100%,50% 79%,0 100%);
}
.coa-folio .ribbon::before {content:'✦';color:#edc783;display:block;text-align:center;font-size:17px;padding:21px 0 11px;margin:0 3px;border-inline:1px solid #d49753}
.coa-folio .small {font:700 12px/1.3 Georgia,'Times New Roman',serif;letter-spacing:2.3px;text-transform:uppercase}
.coa-folio h1,.coa-folio h2,.coa-folio p {margin:0;font-weight:400}
.coa-folio .index h1 {font-size:46px;line-height:1.07;letter-spacing:-1.7px;font-weight:500}
.coa-folio .divider {display:block;color:var(--ochre);width:100%;height:25px;margin:4px 0}
.coa-folio .divider svg {display:block;width:100%;height:100%}
.coa-folio .counter {display:flex;justify-content:space-between;color:#755131;margin:4px 4px 9px;align-items:center}
.coa-folio .entries {flex:1;min-height:0;display:flex;flex-direction:column;overflow-y:auto;scrollbar-width:thin}
.coa-folio .entry {
  width:100%;flex:1 0 65px;display:flex;align-items:center;gap:13px;
  text-align:left;position:relative;border-block:1px solid transparent;border-bottom-color:#94663259;
  padding:4px 11px;cursor:grab;
}
.coa-folio .entry:hover {background-color:#81532f16}
.coa-folio .entry.picked {background:linear-gradient(105deg,#102e30,#234c46 70%,#133536);color:#fff0c9;
  border:1px solid #805e31;box-shadow:inset 0 0 0 2px #203837,inset 0 0 0 3px #c7a5689e}
.coa-folio .entry.picked::after{content:'◆';font-size:10px;color:#f6d899;position:absolute;right:4px;top:calc(50% - 6px)}
.coa-folio .entry .incantation {width:50px;height:50px;flex:none;filter:drop-shadow(0 2px 1px #3c240f48)}
.coa-folio .entry strong {display:block;font-size:23px;font-weight:600;line-height:1.08;letter-spacing:-.6px}
.coa-folio .entry em {display:block;font-size:15px;line-height:1.3;color:#725237;margin-top:3px}
.coa-folio .entry.picked em {color:#e4cb98}
.coa-folio .entry .assigned {margin-left:auto;font-size:16px;width:25px;height:25px;display:grid;place-items:center;border-radius:50%;border:1px solid #997349;color:#654123;margin-right:6px}
.coa-folio .entry.picked .assigned {color:var(--gold);border-color:#ba9b60}
.coa-folio .entry .assigned:empty {visibility:hidden}
.coa-folio .well {display:flex;align-items:center;gap:12px;margin:17px 4px 0;color:#624226}
.coa-folio .meter {flex:1;height:9px;background:#b69a69;box-shadow:0 1px 1px #fef2c6,inset 0 2px 4px #37200c8c;position:relative}
.coa-folio .meter span {position:absolute;inset:1px;background:linear-gradient(#46858d,#194748);transform-origin:left}
.coa-folio .reading {font-size:16px;font-weight:bold}
.coa-folio .plate {display:flex;justify-content:center;height:153px;flex:none}
.coa-folio .plate svg {width:100%;height:100%}
.coa-folio .detail h2 {font-size:37px;line-height:1.06;letter-spacing:-1px}
.coa-folio .description {font-size:17px;line-height:1.26;min-height:48px;margin:8px 0;display:grid;align-content:center}
.coa-folio .figures {display:grid;grid-template-columns:repeat(3,1fr);padding:9px 0;
  border-block:1px solid #90653494;box-shadow:0 2px #fdf1c54d}
.coa-folio .figures span {display:block}
.coa-folio .figures span+span {border-left:1px solid #94663278}
.coa-folio .figures b {font-size:20px;font-weight:600}
.coa-folio .figures small {display:block;font-size:10.5px;font-weight:bold;letter-spacing:1px;text-transform:uppercase;color:#734e30;margin-bottom:3px}
.coa-folio .hand-title {margin:14px 0 7px;color:var(--rust)}
.coa-folio .hands {display:flex;gap:4px}
.coa-folio .hands button {flex:1;padding:5px;font-size:16px;border:1px solid #855b32;box-shadow:inset 0 0 0 2px #efdbb0;background:#b8935622}
.coa-folio .hands button:hover:not(:disabled){background:#ac86595c}
.coa-folio .hands button[aria-pressed=true]{background:#683227;color:#ffedc8;box-shadow:inset 0 0 0 2px #894f38;border-color:#5f271d}
.coa-folio .hands button:disabled:not([aria-pressed=true]){opacity:.43;border-color:#a78854}
.coa-folio .grip {font-style:italic;font-size:14px;color:#674933;margin:5px 0 11px;line-height:1.2}
.coa-folio .select {margin-top:auto;min-height:42px;font-size:19px;letter-spacing:.45px;
  background:linear-gradient(#28534f,#123536);border:1px solid #594124;box-shadow:inset 0 0 0 2px #203837,inset 0 0 0 3px #d5ae6e,0 2px 2px #452b1547;color:#fff1ce}
.coa-folio .select:hover{background:#316860}
.coa-folio .folio-right {position:relative;width:396px;display:flex;flex-direction:column;align-items:center;justify-content:center;text-align:center;color:#f4e2be}
.coa-folio .folio-right h2 {font-size:31px;letter-spacing:.4px;text-shadow:0 2px 3px #000}
.coa-folio .folio-right .divider {width:214px;color:#d0a76c}
.coa-folio .compass {width:388px;height:388px;position:relative;filter:drop-shadow(0 10px 14px #0006);flex:none}
.coa-folio .instrument {position:absolute;inset:0;width:100%;height:100%}
.coa-folio .segment {fill:#172c2e;stroke:#796340;stroke-width:1}
.coa-folio .segment.occupied {fill:#213b3c;stroke:#a0804d}
.coa-folio .segment.over {fill:url(#coa-selection);stroke:#ffdc88;stroke-width:2.6}
.coa-folio .segment.dropping {fill:#7f562a;stroke:#ffdc88;stroke-width:2.6}
.coa-folio .slot {position:absolute;width:19%;height:19%;transform:translate(-50%,-50%);display:grid;place-items:center;color:var(--gold);border-radius:50%}
.coa-folio .slot .incantation{width:74%;height:74%;filter:drop-shadow(0 2px 4px #0009)}
.coa-folio .slot.over .incantation{width:84%;height:84%}
.coa-folio .slot .plus{font-size:29px;opacity:.52;font-weight:normal}
.coa-folio .slot .number {color:#e1c08d;position:absolute;top:85%;font:bold 13px/1 Georgia,serif;display:grid;place-items:center;
   background:#14272a;border-radius:50%;width:20px;height:20px;border:1px solid #85693e}
.coa-folio .slot.over .number {background:var(--gold);color:#1b2b2b}
.coa-folio .slot .number{left:calc(50% - 10px)}
.coa-folio .hub {width:34%;height:34%;position:absolute;left:33%;top:33%;border-radius:50%;display:flex;flex-direction:column;align-items:center;justify-content:center;gap:4px;pointer-events:none}
.coa-folio .hub strong {font-size:24px;font-weight:500;line-height:1.1}
.coa-folio .hub span {font-size:15px;color:#e5c58a}
.coa-folio .hub em {font-size:13px;line-height:1.2;color:#cbdbce}
.coa-folio .assign-hint{font-size:17px;line-height:1.38;max-width:337px;color:#f2e5c9;min-height:49px;margin:9px 0 5px}
.coa-folio .remove {font:16px Georgia,serif;color:#ebc180;border-bottom:1px solid #cca3668c;padding:4px 0}
.coa-folio .remove:hover {color:#fff1c4;border-color:#ffe3a2}
.coa-folio .remove:disabled {visibility:hidden}
.coa-folio .close {position:absolute;right:19px;top:7px;color:#e8d1a5;display:flex;gap:9px;align-items:center;font-size:16px}
.coa-folio .close:hover {color:white}
.coa-folio .footer {position:absolute;bottom:3px;left:0;width:100%;display:flex;gap:22px;justify-content:center;color:#ead9ba;font-size:16px;align-items:center;text-shadow:0 1px 3px #000}
.coa-folio kbd {font:600 13px Georgia,serif;color:#ffe3ac;background:#192527de;border:1px solid #a1875f;border-radius:3px;padding:3px 7px;margin-right:5px}
.coa-folio .dragging {position:fixed;pointer-events:none;transform:translate(-50%,-50%);width:60px;height:60px;filter:drop-shadow(0 5px 8px #000b);z-index:10}
.coa-folio .dragging svg{width:100%;height:100%}
.coa-folio.wheel {background:radial-gradient(ellipse at center,#0d191b86,#0a10189e);pointer-events:none}
.coa-folio.wheel .tome, .coa-folio.wheel .close,.coa-folio.wheel .remove {display:none}
.coa-folio.wheel .compass{width:468px;height:468px}
.coa-folio.wheel .folio-right{width:580px}
.coa-folio.wheel .folio-right h2{font-size:24px;color:#ffe7bb}
.coa-folio.wheel .hub strong{font-size:30px}
.coa-folio.wheel .hub span{font-size:18px}
.coa-folio.wheel .hub em{font-size:16px}
.coa-folio.wheel .assign-hint {color:#fff0cc;max-width:560px;min-height:24px;text-shadow:0 1px 4px #000}
.coa-folio.wheel .footer{bottom:13px;font-size:17px}
`;
