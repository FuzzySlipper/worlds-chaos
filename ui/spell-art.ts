// Shared plates for the catalogue, page and compass. The art is static so
// moving the pointer around the compass never rebuilds the engraved lines.
const palette: Record<string, [string, string, string]> = {
  bolt: ['#112839', '#3489b1', '#93eeff'],
  fireball: ['#36151c', '#c74418', '#ffb241'],
  beam: ['#211734', '#7757c7', '#deb5ff'],
  shield: ['#322214', '#b8751b', '#ffe188'],
};

function star(x: number, y: number, size: number, ink: string): string {
  return `<path transform="translate(${x} ${y}) scale(${size})"
    fill="${ink}" d="M0 -1L.15 -.16 1 0 .15 .16 0 1 -.15 .16 -1 0 -.15 -.16Z"/>`;
}

function plate(id: string): string {
  const [shadow, middle, bright] = palette[id]!;
  const line = (path: string, width: number, colour: string, opacity = 1) =>
    `<path d="${path}" fill="none" stroke="${colour}" stroke-width="${width}" opacity="${opacity}"/>`;
  let ink = '';
  if (id === 'bolt') {
    const forks = 'M-46 -11L-28 -15 -14 -6 -5 -8 M-32 -34L-23 -17 -13 -15 -8 -5 M5 8L21 13 25 22 39 27 M-4 14L-4 30 -14 40 M1 -10L20 -13 28 -19 44 -18';
    ink = line(forks, 3, middle) + line(forks, .9, bright)
      + `<path fill="${middle}" d="M23 -46L-24 5 -6 6 -24 46 25 -7 5 -8Z"/>
        <path fill="${bright}" d="M23 -46L-20 3 0 3 -24 46 21 -5 3 -5Z"/>
        <path fill="#fffde0" d="M23 -46L-11 -1 6 -1 -24 46 16 -4 -2 -4Z"/>`
      + star(-4, 0, 20, '#fffed7');
  } else if (id === 'fireball') {
    ink = `<path fill="#aa2b12" d="M-33 8 Q-36 -12 -15 -24 L-19 -12 Q6 -22 -3 -48 Q14 -40 12 -21 L22 -33 Q27 -22 22 -10 L37 -18 Q29 5 23 18 Q9 46 -18 33 Q-36 26 -33 8"/>
      <path fill="#ff6d16" d="M-28 4L-20 -13 -22 4 Q-14 -9 -2 -18 Q7 -27 3 -39 Q16 -25 10 -11 L21 -22 16 2 28 -8 Q25 31 -5 34 Q-31 32 -28 4"/>
      <path fill="#ffd448" d="M-20 5 Q-14 9 -10 -4 L-9 -14 -6 -8 5 -22 4 -1 17 -10 11 5 18 3 Q13 28 -6 28 Q-26 29 -20 5"/>
      <circle fill="#fff6b5" cx="-6" cy="12" r="12"/>
      <path fill="none" stroke="#ffa71f" stroke-width="3" d="M-40 -9L-34 -17 M-19 -34L-15 -39 M32 8L38 -1 M35 -27L39 -35"/>`
      + star(-6, 11, 22, '#fffef0');
  } else if (id === 'beam') {
    const rays = 'M-36 27Q-4 35 2 -2T39 -32 M-38 35Q-26 -4 -2 -3T35 -30';
    ink = line(rays, 4, middle) + line(rays, 1.6, bright)
      + line('M-39 38L28 -23', 12, middle, .7)
      + line('M-39 38L28 -23', 6, bright) + line('M-39 38L28 -23', 2.8, '#fff9eb')
      + line('M19 -44L36 -13 2 -13Z M3 -32L36 -32 19 -3Z', 1.3, bright)
      + star(19, -23, 24, '#fffce0') + star(-18, 18, 11, '#fff6fb');
  } else {
    ink = `<path d="M0 -37Q10 -29 30 -26L28 2Q25 26 0 41Q-25 26 -28 2L-30 -26Q-10 -29 0 -37Z"
      fill="#593716" stroke="#ffe284" stroke-width="3"/>
      <path d="M0 -30L23 -21 21 0Q19 20 0 34Z" fill="#ab6821"/>`
      + line('M0 -30L23 -21 21 0Q19 20 0 34Q-19 20 -21 0L-23 -21Z', 1.5, bright)
      + star(0, -1, 23, bright) + star(0, -1, 12, '#fffcea');
  }
  const rays = Array.from({ length: 40 }, (_, i) =>
    `<path transform="rotate(${i * 9})" d="M0 -47V-${i % 5 === 0 ? 33 : 43}" stroke="${bright}" stroke-width=".7" opacity=".65"/>`).join('');
  return `<symbol id="coa-art-${id}" viewBox="-52 -52 104 104">
    <defs><radialGradient id="coa-ink-${id}"><stop stop-color="${middle}"/><stop offset=".75" stop-color="${shadow}"/><stop offset="1" stop-color="#101a1b"/></radialGradient></defs>
    <circle r="50" fill="url(#coa-ink-${id})" stroke="#a57b44" stroke-width="2"/>
    <g fill="none" opacity=".62" stroke="${bright}" stroke-width=".6"><circle r="46"/><circle r="34"/>
      <path d="M0 -40L40 0 0 40 -40 0Z M-28 -28H28V28H-28Z"/></g>
    ${rays}${star(34, 10, 5, bright)}${star(-29, -23, 4, bright)}${star(8, 34, 3, bright)}${ink}</symbol>`;
}

export function engravings(): string {
  return `<svg width="0" height="0" style="position:absolute" aria-hidden="true"><defs>
    ${Object.keys(palette).map(plate).join('')}</defs></svg>`;
}

export function glyph(id: string): string {
  if (!Object.hasOwn(palette, id)) return '';
  return `<svg class="incantation" viewBox="0 0 104 104" aria-hidden="true"><use href="#coa-art-${id}" width="104" height="104"/></svg>`;
}

export function diagram(id: string): string {
  const ticks = Array.from({ length: 96 }, (_, i) =>
    `<path transform="rotate(${i * 3.75})" d="M0 -82V-${i % 4 === 0 ? 73 : 79}"/>`).join('');
  const petals = Array.from({ length: 12 }, (_, i) =>
    `<ellipse rx="30" ry="75" transform="rotate(${i * 15})"/>`).join('');
  return `<svg viewBox="-150 -92 300 184" aria-hidden="true">
    <g stroke="#926834" fill="none" stroke-width=".85">
      <path d="M-145 0H145M-114 -5H114M-114 5H114M0 -90V90M-66 -66L66 66M66 -66L-66 66"/>
      <circle r="83"/><circle r="71"/><circle r="56"/>${ticks}
      <g opacity=".56">${petals}</g>
      <path d="M-126 -15L-111 0 -126 15 -141 0Z M126 -15L141 0 126 15 111 0Z"/>
    </g>
    ${[-126, -93, 93, 126].map(x => star(x, 0, Math.abs(x) > 100 ? 10 : 5, '#8b4b29')).join('')}
    <use href="#coa-art-${id}" x="-54" y="-54" width="108" height="108"/>
  </svg>`;
}

export function flourish(): string {
  return `<svg viewBox="0 0 260 24" aria-hidden="true"><path d="M0 12H112L130 3 148 12H260 M67 16H111L130 21 149 16H193"
    fill="none" stroke="currentColor"/>${star(130, 12, 10, 'currentColor')}${star(103, 12, 4, 'currentColor')}${star(157, 12, 4, 'currentColor')}</svg>`;
}

export function compass(): string {
  const ticks = Array.from({ length: 120 }, (_, i) =>
    `<path transform="rotate(${i * 3})" d="M0 -185V-${i % 5 === 0 ? 177 : 182}"/>`).join('');
  const cell = Array.from({ length: 8 }, (_, i) => `
    <g transform="rotate(${i * 45})"><path class="segment" data-segment="${i + 1}"
      d="M-63.6 -157.6 A170 170 0 0 1 63.6 -157.6 L30 -75 A81 81 0 0 0 -30 -75Z"/>
      <path d="M0 -175l4 6 -4 6 -4 -6Z" fill="#d3b278"/></g>`).join('');
  return `<svg class="instrument" viewBox="-200 -200 400 400" aria-hidden="true">
    <defs>
      <radialGradient id="coa-lacquer"><stop stop-color="#263e42"/><stop offset=".85" stop-color="#122326"/><stop offset="1" stop-color="#0b1216"/></radialGradient>
      <linearGradient id="coa-brass" x2="0.8" y2="1"><stop stop-color="#967044"/><stop offset=".35" stop-color="#f1d99b"/><stop offset=".70" stop-color="#88613a"/><stop offset="1" stop-color="#dfbd71"/></linearGradient>
      <radialGradient id="coa-selection"><stop stop-color="#547566"/><stop offset="1" stop-color="#225356"/></radialGradient>
    </defs>
    <circle r="191" fill="#1e1712" stroke="url(#coa-brass)" stroke-width="4"/>
    <circle r="186" fill="url(#coa-lacquer)" stroke="#6d512b" stroke-width="1.4"/>
    <g stroke="#c6a66e" stroke-width="1" opacity=".8">${ticks}</g>
    <circle r="174" fill="none" stroke="#a88750"/>
    ${cell}
    <circle r="76" fill="url(#coa-lacquer)" stroke="url(#coa-brass)" stroke-width="2.5"/>
    <circle r="71" fill="none" stroke="#806745"/>
    ${[0, 90, 180, 270].map(angle => `<g transform="rotate(${angle}) translate(0 -190)"><path d="M0 -9L7 0 0 9 -7 0Z" fill="#201715" stroke="#ebca89"/>${star(0, 0, 5, '#dfba72')}</g>`).join('')}
  </svg>`;
}
