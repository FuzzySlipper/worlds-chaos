// Wind Road. Four dye lots, four story hangings, matching rugs, valances
// and small cushion faces. The motifs belong to the caravan's own trades.
const ink = 0x202036,
  wine = 0x762432,
  red = 0xc84835,
  gold = 0xeaa640,
  oat = 0xffde9b,
  milk = 0xffedc7,
  lake = 0x248987,
  blue = 0x32457c,
  night = 0x203358,
  plum = 0x853451,
  pine = 0x174255,
  reed = 0x94c7ac;
export const lots = [
  [wine, red, gold, milk, lake, night],
  [pine, lake, oat, milk, red, plum],
  [night, blue, reed, oat, gold, wine],
  [0xa04c23, gold, milk, oat, plum, pine],
];

export function weave(tile, roll) {
  for (const [id, [base, light, edge, cream, accent, deep]] of lots.entries()) {
    function diamond(p, x, y, r, c) {
      for (let j = -r; j <= r; j++) p.line(x - r + Math.abs(j), y + j, x + r - Math.abs(j), y + j, c);
    }
    function knot(p, x, y, r) {
      const h = Math.floor(r / 2);
      diamond(p, x, y, r, edge);
      diamond(p, x, y, r - 2, deep);
      p.rect(x - h, y - h, 2 * h + 1, 2 * h + 1, accent);
      diamond(p, x, y, h, cream);
      diamond(p, x, y, h - 2, base);
      diamond(p, x, y, 1, light);
    }
    function band(p, w, h, swatch) {
      p.rect(0, 0, w, h, base);
      for (const [i, dye] of [
        [0, ink],
        [1, edge],
        [3, deep],
        [4, light],
        [11, deep],
        [12, edge],
        [14, accent],
      ])
        p.border(i, i, w - 2 * i, h - 2 * i, dye);
      for (let x = 9; x < w - 6; x += 12)
        for (const y of [7, h - 8]) {
          diamond(p, x, y, 3, cream);
          diamond(p, x, y, 1, deep);
          p.rect(x + 4, y - 1, 5, 2, deep);
        }
      for (let y = 15; y < h - 12; y += 12)
        for (const x of [7, w - 8]) {
          diamond(p, x, y, 4, swatch ? accent : deep);
          diamond(p, x, y, 2, edge);
        }
    }
    function fringe(p, x, y, dx, dy, len) {
      const n = 5 + Math.floor(roll() * len);
      p.line(x, y, x + dx * n, y + dy * n, roll() < 0.32 ? edge : cream);
    }

    // A bound field below a narrow pole sleeve. Leave space around the
    // central image, like the large patches of plain felt in the tent.
    tile(512 + id * 128, 0, 128, 176, (p) => {
      band(p, 128, 161, true);
      for (let x = 2; x < 126; x += 2) fringe(p, x, 161, 0, 1, 8);
      for (const x of [23, 104]) for (const y of [24, 136]) knot(p, x, y, 8);
      for (let x = 32; x <= 96; x += 4) {
        const h = 2 + Math.abs(((x / 4) % 8) - 4);
        for (const y of [19, 141]) p.rect(x, y - h / 2, 3, h, light);
      }
      if (id === 0) {
        // Last light crossing a high pass. Two tiny wagons take the
        // lower trail while the wind draws three long ribbons over them.
        p.oval(66, 63, 23, 23, gold);
        p.oval(66, 63, 19, 19, oat);
        for (let j = 0; j < 3; j++) {
          const y = 44 + j * 8;
          for (let x = 20 + j * 5; x <= 93 + j * 5; x++) {
            const w = y + Math.floor(4 * Math.sin((x + j * 6) / 13));
            p.rect(x, w, 1, 3, j === 1 ? red : milk);
          }
        }
        for (let x = 16; x < 112; x++) {
          const y = Math.min(62 + Math.abs(x - 38), 70 + Math.abs(x - 89), 82 + Math.abs(x - 66));
          const v = Math.min(97 + Math.abs(x - 20) * 0.42, 89 + Math.abs(x - 103) * 0.6);
          p.line(x, y, x, 117, night);
          p.line(x, y, x, y + Math.max(1, 8 - (y % 31) * 0.35), reed);
          p.line(x, v, x, 118, lake);
          p.line(x, 103 + Math.sin(x * 0.075) * 7, x, 122, deep);
        }
        for (const [x, y] of [
          [36, 110],
          [70, 116],
        ]) {
          p.oval(x + 8, y - 6, 9, 5, cream);
          p.rect(x - 1, y - 6, 19, 7, cream);
          p.rect(x + 6, y - 11, 4, 10, red);
          p.rect(x - 4, y, 27, 2, gold);
          for (const d of [1, 14]) {
            p.oval(x + d, y + 4, 4, 4, ink);
            diamond(p, x + d, y + 4, 2, edge);
          }
        }
        p.line(28, 129, 99, 129, gold);
      } else if (id === 1) {
        // Paired swifts, counterchanging wing and tail.
        function swift(cx, cy, sign, feather) {
          const line = (x, y, u, v, c) => p.line(cx + x * sign, cy + y, cx + u * sign, cy + v, c);
          for (let j = 0; j < 7; j++) {
            line(-8, 1 + j, 16, -6 + j, feather);
            line(2 + j, 0, 18 + j, 12, feather);
            line(-5 + j, 2, -22 + j, -14, feather);
            line(-22 + j, -14, -35 + j, -17, feather);
          }
          line(-21, -11, -7, -1, accent);
          line(11, -2, 22, -4, edge);
          line(13, -3, 14, -3, ink);
          for (let j = 0; j < 3; j++) {
            line(-6, 2 + j, -28, 13 + j, feather);
            line(-9, 6 + j, -21, 22 + j, edge);
            line(10 + j, 6, 30 + j, 15, feather);
          }
        }
        p.oval(84, 42, 11, 11, red);
        swift(59, 56, 1, milk);
        swift(70, 101, -1, oat);
        for (const [x, y] of [
          [28, 86],
          [98, 73],
          [43, 126],
          [85, 85],
        ])
          diamond(p, x, y, 3, lake);
      } else if (id === 2) {
        // Two iron tyres, bright ash spokes and the axle cap.
        for (const [r, c] of [
          [43, accent],
          [41, ink],
          [38, edge],
          [35, light],
          [31, night],
        ])
          p.oval(64, 80, r, r, c);
        for (let i = 0; i < 12; i++) {
          const a = (i * Math.PI) / 6;
          for (let j = -1; j <= 1; j++)
            p.line(64 + j, 80, 64 + j + 33 * Math.sin(a), 80 + 33 * Math.cos(a), cream);
          diamond(p, 64 + 27 * Math.sin(a), 80 + 27 * Math.cos(a), 4, red);
        }
        knot(p, 64, 80, 15);
      } else {
        // Three ears of grain and the long, split tails of a sail.
        p.oval(64, 70, 34, 34, deep);
        p.oval(64, 70, 31, 31, plum);
        for (const x of [40, 64, 88]) {
          const y = x === 64 ? 33 : 50;
          for (let i = 0; i < 4; i++) p.line(x + i - 2, y + 4, 60 + i + (x - 64) * 0.5, 124, gold);
          for (let j = 0; j < 5; j++)
            for (const sign of [-1, 1])
              for (let i = 0; i < 5; i++)
                p.line(x, y + 10 + j * 9 + i, x + 9 * sign, y + j * 9 + i, j % 2 ? gold : cream);
          diamond(p, x, y, 4, edge);
        }
        for (let j = 0; j < 5; j++) {
          p.line(24, 105 + j, 70, 119 + j, lake);
          p.line(70, 119 + j, 102, 101 + j, lake);
          p.line(69, 119 + j, 97, 126 + j, edge);
        }
      }
    });

    const rugX = 512 + (id % 2) * 256,
      rugY = 176 + 124 * Math.floor(id / 2);
    tile(rugX + 10, rugY + 2, 236, 120, (p) => band(p, 236, 120, false));
    tile(rugX, rugY, 256, 124, (p) => {
      for (let y = 5; y < 119; y += 2) {
        fringe(p, 9, y, -1, 0, 4);
        fringe(p, 246, y, 1, 0, 4);
      }
      for (let i = 0; i < 3; i++) {
        const x = 56 + i * 72,
          r = i === 1 ? 36 : 27;
        for (let j = -r; j <= r; j++) {
          const h = r - Math.floor(Math.abs(j) / 3) * 3;
          p.line(x - h, 62 + j, x + h, 62 + j, deep);
          for (const s of [-1, 1]) p.line(x + s * h, 62 + j, x + s * (h - 2), 62 + j, edge);
        }
        knot(p, x, 62, r - 9);
        for (const s of [-1, 1]) for (const t of [-1, 1]) diamond(p, x + s * 22, 62 + t * 26, 4, light);
      }
      for (const x of [92, 164]) for (const y of [39, 85]) knot(p, x, y, 10);
    });

    tile(512 + id * 128, 424, 128, 48, (p) => {
      p.rect(0, 1, 128, 34, deep);
      for (let x = 0; x < 128; x++) {
        const d = Math.abs((x % 32) - 16);
        p.line(x, 5, x, 31, base);
        p.line(x, 8 + d, x, 11 + d, edge);
        p.line(x, 15 + d, x, 18 + d, accent);
        if (x % 2 === 0) fringe(p, x, 35, 0, 1, 7);
      }
      for (let x = 16; x < 128; x += 32) diamond(p, x, 23, 5, cream);
      for (const y of [3, 32]) p.rect(0, y, 128, 1, cream);
    });

    for (let i = 0; i < 2; i++)
      tile(512 + id * 128 + i * 64, 472, 64, 40, (p) => {
        p.rect(0, 0, 64, 40, i === 0 ? base : deep);
        p.border(1, 1, 62, 38, edge);
        p.border(4, 4, 56, 32, light);
        knot(p, 32, 20, 13);
        for (const x of [12, 52]) diamond(p, x, 20, 4, i === 0 ? accent : cream);
      });
  }
}
