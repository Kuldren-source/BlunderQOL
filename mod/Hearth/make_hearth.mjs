// Builds the viking hearth: hearth.bin (mesh), its textures, and a preview picture. Usage: node make_hearth.mjs <preview.png> [<folder with other stone and wood textures> <folder for the result>]
// Meters, y up, front is -z, x to the right. 4.0 long, 1.6 deep, 2.1 high. Flame zone on the left, cooking zone on the right.
import fs from 'fs'; import zlib from 'zlib'; import path from 'path'; import { fileURLToPath } from 'url'; import { dec, size, enc } from './pngio.mjs';
const HERE = path.dirname(fileURLToPath(import.meta.url));
let seed = 7; const rnd = () => { seed = (seed + 0x6D2B79F5) | 0; let t = Math.imul(seed ^ seed >>> 15, 1 | seed); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0) / 4294967296; }, rr = (a, b) => a + (b - a) * rnd();
const sub = (a, b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]], add = (a, b) => [a[0] + b[0], a[1] + b[1], a[2] + b[2]], mul = (a, k) => [a[0] * k, a[1] * k, a[2] * k], dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2], cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]], norm = a => mul(a, 1 / (Math.hypot(...a) || 1));

// ---- Mesh ----
const STONE = 0, WOOD = 1, KNOT = 2, IRON = 3, COAL = 4, RUNE = 5, BONE = 6, BRICK = 7, DARK = 8, PALE = 9, EMBER = 10, MATS = 11;
const V = [], N = [], U = [], T = Array.from({ length: MATS }, () => []);
const vert = (p, n, uv) => { V.push(p); N.push(n); U.push(uv); return V.length - 1; };
const tri = (m, a, b, c) => { const f = cross(sub(V[b], V[a]), sub(V[c], V[a])); if (Math.hypot(...f) < 1e-10) return; dot(f, add(add(N[a], N[b]), N[c])) >= 0 ? T[m].push(a, b, c) : T[m].push(a, c, b); };
const quad = (m, a, b, c, d) => { tri(m, a, b, c); tri(m, a, c, d); };
const ident = [[1, 0, 0], [0, 1, 0], [0, 0, 1]], rotY = a => [[Math.cos(a), 0, -Math.sin(a)], [0, 1, 0], [Math.sin(a), 0, Math.cos(a)]], rotZ = a => [[Math.cos(a), Math.sin(a), 0], [-Math.sin(a), Math.cos(a), 0], [0, 0, 1]], rotX = a => [[1, 0, 0], [0, Math.cos(a), Math.sin(a)], [0, -Math.sin(a), Math.cos(a)]];
const put = (M, v) => add(add(mul(M[0], v[0]), mul(M[1], v[1])), mul(M[2], v[2])), mm = (A, B) => B.map(r => put(A, r));

// A box with softened edges. jit makes it a rough stone, along says which way the wood grain runs, strip lays a texture once over each long side.
function box(m, c, s, { M = ident, ch = .012, jit = 0, tile = 1.1, along = -1, strip = false, taper = null } = {}) {
  const h = mul(s, .5); ch = Math.min(ch, ...h.map(x => x * .6)); const cor = {}, off = [rnd() * 7, rnd() * 7]; if (along < 0) along = s.indexOf(Math.max(...s));
  for (const x of [-1, 1]) for (const y of [-1, 1]) for (const z of [-1, 1]) cor[[x, y, z]] = [x * h[0] + rr(-jit, jit), y * h[1] + rr(-jit, jit) * .7, z * h[2] + rr(-jit, jit)];
  if (taper) for (const k in cor) { const y = +k.split(',')[1]; if (y > 0) { cor[k][0] = cor[k][0] * taper[0] + (taper[2] || 0); cor[k][2] *= taper[1]; } }
  const id = {}; for (let ax = 0; ax < 3; ax++) for (const sg of [-1, 1]) {
    const a1 = (ax + 1) % 3, a2 = (ax + 2) % 3, n = [0, 0, 0]; n[ax] = sg; const nw = put(M, n), g = [];
    for (const [i, j] of [[-1, -1], [1, -1], [1, 1], [-1, 1]]) {
      const k = [0, 0, 0]; k[ax] = sg; k[a1] = i; k[a2] = j; const p = [...cor[k]]; p[a1] -= i * ch; p[a2] -= j * ch;
      let uu = p[a1], vv = p[a2]; if (a1 === along) [uu, vv] = [vv, uu];
      const uv = strip && ax !== along ? [.5 + .5 * (a1 === along ? j : i), (p[along] + h[along]) / .8] : [uu / tile + off[0], vv / tile + off[1]];
      g.push(id[k + '|' + ax] = vert(add(c, put(M, p)), nw, uv));
    }
    quad(m, ...g);
  }
  for (const [a, b, e] of [[0, 1, 2], [1, 2, 0], [0, 2, 1]]) for (const i of [-1, 1]) for (const j of [-1, 1]) { const k = t => { const q = [0, 0, 0]; q[a] = i; q[b] = j; q[e] = t; return q; }; quad(m, id[k(-1) + '|' + a], id[k(1) + '|' + a], id[k(1) + '|' + b], id[k(-1) + '|' + b]); }
  for (const x of [-1, 1]) for (const y of [-1, 1]) for (const z of [-1, 1]) { const k = [x, y, z]; tri(m, id[k + '|0'], id[k + '|1'], id[k + '|2']); }
}
// A round tube along points, with a radius per point.
function tube(m, pts, r, { n = 8, cap = true, tile = .4, capM = m } = {}) {
  const R = i => Array.isArray(r) ? r[i] : r; let up = null, prev = null, L = 0; const o = rnd() * 5;
  pts.forEach((p, i) => {
    const d = norm(sub(pts[Math.min(i + 1, pts.length - 1)], pts[Math.max(i - 1, 0)])); if (!up) up = Math.abs(d[1]) > .9 ? [1, 0, 0] : [0, 1, 0]; const s = norm(cross(d, up)); up = norm(cross(s, d)); if (i) L += Math.hypot(...sub(p, pts[i - 1]));
    const ring = []; for (let k = 0; k <= n; k++) { const a = k / n * Math.PI * 2, q = add(mul(s, Math.cos(a)), mul(up, Math.sin(a))); ring.push(vert(add(p, mul(q, R(i))), q, [k / n * .5 + o, L / tile])); }
    if (prev) for (let k = 0; k < n; k++) quad(m, prev[k], prev[k + 1], ring[k + 1], ring[k]);
    if (cap && (i === 0 || i === pts.length - 1)) { const nn = mul(d, i ? 1 : -1), c = vert(p, nn, [o, .5]), rim = []; for (let k = 0; k <= n; k++) { const a = k / n * Math.PI * 2, q = add(mul(s, Math.cos(a)), mul(up, Math.sin(a))); rim.push(vert(add(p, mul(q, R(i))), nn, [o + .08 * Math.cos(a), .5 + .08 * Math.sin(a)])); } for (let k = 0; k < n; k++) tri(capM, c, rim[k], rim[k + 1]); }
    prev = ring;
  });
}
const arc = (c, r, a0, a1, n, f) => Array.from({ length: n + 1 }, (_, i) => { const a = a0 + (a1 - a0) * i / n; return add(c, f(r * Math.cos(a), r * Math.sin(a))); });
const inXY = (x, y) => [x, y, 0], inYZ = (x, y) => [0, y, x], inXZ = (x, y) => [x, 0, y];
// A shape turned around the y axis.
function lathe(m, c, prof, n = 18) { let prev = null; prof.forEach((q, i) => { const a = prof[Math.max(i - 1, 0)], b = prof[Math.min(i + 1, prof.length - 1)], d = [b[0] - a[0], b[1] - a[1]], ring = []; for (let k = 0; k <= n; k++) { const t = k / n * Math.PI * 2; ring.push(vert(add(c, [q[0] * Math.cos(t), q[1], q[0] * Math.sin(t)]), norm([d[1] * Math.cos(t), -d[0], d[1] * Math.sin(t)]), [k / n * 2, i * .2])); } if (prev) for (let k = 0; k < n; k++) quad(m, prev[k], prev[k + 1], ring[k + 1], ring[k]); prev = ring; }); }
const rivet = (c, n) => { const p = add(c, mul(n, .012)); tube(IRON, [c, p], [.013, .008], { n: 6 }); };

// One course of rough stones from a to b along x or z. gap leaves a hole.
function course(ax, a, b, at, y0, y1, th, { min = .17, max = .36, m = STONE, gap = null, jit = .009, ch = .022 } = {}) {
  let p = a; while (p < b - .01) {
    let l = Math.min(rr(min, max), b - p); if (b - p - l < min * .7) l = b - p; let q = p + l;
    if (gap && q > gap[0] && p < gap[1]) { if (p < gap[0] - .05) q = gap[0]; else { p = gap[1]; continue; } }
    const s = [th + rr(-.012, .014), y1 - y0 - .008, q - p - .01], c = [at, (y0 + y1) / 2, (p + q) / 2]; box(m, ax === 'x' ? [c[2], c[1], c[0]] : c, ax === 'x' ? [s[2], s[1], s[0]] : s, { ch, jit, tile: 1.3 }); p = q;
  }
}
const X0 = -1.93, X1 = 1.93, Z = .73, W = .24, MID = -.1, NICHE = [.72, 1.42], BED = .25;
// Footing, walls and capstones
for (const z of [-Z, Z]) course('x', X0 - .07, X1 + .07, z, 0, .1, .2, { min: .28, max: .5 }); for (const x of [X0, X1]) course('z', -Z + .06, Z - .06, x, 0, .1, .2, { min: .28, max: .45 });
for (const [y0, y1] of [[.09, .2], [.2, .3], [.3, .405]]) {
  course('x', X0 + .02, X1 - .02, -Z + W / 2, y0, y1, W, { gap: NICHE }); course('x', X0 + .02, X1 - .02, Z - W / 2, y0, y1, W);
  course('z', -Z + W, Z - W, X1 - W / 2 - .02, y0, y1, W); course('z', -Z + W, Z - W, X0 + W / 2 + .02, y0, y1, W); course('z', -Z + W, Z - W, MID, y0, y1, .26);
}
for (const z of [-Z + W / 2, Z - W / 2]) course('x', X0 - .01, X1 + .01, z, .4, .515, W + .05, { min: .26, max: .44, jit: .014, ch: .03 }); for (const x of [X0 + W / 2 + .01, X1 - W / 2 - .01, MID]) course('z', -Z + W + .03, Z - W - .03, x, .4, .515, W + .06, { min: .24, max: .4, jit: .014, ch: .03 });
// The dark behind the joints, and the mouth of the wood store
for (const [a, b] of [[X0 + .04, NICHE[0]], [NICHE[1], X1 - .04]]) box(DARK, [(a + b) / 2, .25, -Z + W / 2], [b - a, .44, W - .03], { ch: .004 }); box(DARK, [0, .25, Z - W / 2], [X1 - X0 - .08, .44, W - .03], { ch: .004 });
for (const x of [X0 + W / 2 + .02, X1 - W / 2 - .02, MID]) box(DARK, [x, .25, 0], [W - .03, .44, 2 * Z - .1], { ch: .004 }); box(DARK, [1.07, .24, -.33], [.8, .4, .04], { ch: .004 }); box(DARK, [1.07, .095, -.55], [.72, .02, .42], { ch: .004 });
for (let r = 0; r < 3; r++) for (let i = 0; i < 6 - r; i++) { const x = 1.07 + (i - (5 - r) / 2) * .112, y = .155 + r * .09, z = -.72 + rr(0, .05), q = .049 + rr(-.006, .004); tube(WOOD, [[x + rr(-.01, .01), y, z], [x + rr(-.01, .01), y + rr(-.006, .006), -.38]], q, { n: 9, capM: PALE }); }
// Fire beds
for (const [a, b] of [[X0 + W, MID - .13], [MID + .13, X1 - W]]) {
  const nx = 26, nz = 18, id = [], za = -Z + W - .02, zb = Z - W + .02, hh = []; for (let i = 0; i <= nx; i++) for (let j = 0; j <= nz; j++) hh.push(BED - .02 + .035 * rnd()); const H = (i, j) => hh[Math.max(0, Math.min(nx, i)) * (nz + 1) + Math.max(0, Math.min(nz, j))];
  for (let i = 0; i <= nx; i++) for (let j = 0; j <= nz; j++) { const x = a + (b - a) * i / nx, z = za + (zb - za) * j / nz; id.push(vert([x, H(i, j), z], norm([-(H(i + 1, j) - H(i - 1, j)) * 9, 1, -(H(i, j + 1) - H(i, j - 1)) * 9]), [x / .7, z / .7])); }
  for (let i = 0; i < nx; i++) for (let j = 0; j < nz; j++) quad(COAL, id[i * (nz + 1) + j], id[(i + 1) * (nz + 1) + j], id[(i + 1) * (nz + 1) + j + 1], id[i * (nz + 1) + j + 1]);
  for (let i = 0; i < 150; i++) { const s = rr(.03, .075), hot = i % 3 === 0; box(hot ? EMBER : rnd() < .75 ? COAL : DARK, [rr(a + .06, b - .06), BED + (hot ? rr(-.012, .002) : rr(-.005, .02)), rr(za + .06, zb - .06)], [s, s * .8, s * rr(.8, 1.2)], { ch: s * .25, jit: s * .15, M: mm(rotY(rr(0, 6)), rotX(rr(-.5, .5))), tile: .7 }); }
  for (const z of [za + .015, zb - .015]) for (const [y0, y1, sh] of [[.24, .32, 0], [.32, .4, .08]]) course('x', a - sh * .5, b, z, y0, y1, .05, { min: .15, max: .19, m: BRICK, jit: .003, ch: .008 }); for (const x of [a + .012, b - .012]) for (const [y0, y1] of [[.24, .32], [.32, .4]]) course('z', za, zb, x, y0, y1, .05, { min: .15, max: .19, m: BRICK, jit: .003, ch: .008 });
}
// Timber frame
const POSTS = [-1.8, MID, 1.8], BY = 1.92;
for (const x of POSTS) {
  box(KNOT, [x, 1.27, 0], [.17, 1.52, .17], { ch: .014, strip: true, along: 1 }); box(WOOD, [x, 2.055, 0], [.235, .07, .235], { ch: .022, along: 0 }); box(STONE, [x, .53, 0], [.3, .06, .3], { ch: .02, jit: .01 });
  for (const y of [.64, 1.36]) { box(IRON, [x, y, 0], [.19, .055, .19], { ch: .006 }); for (const s of [-1, 1]) for (const d of [-.05, .05]) { rivet([x + d, y, .095 * s], [0, 0, s]); rivet([x + .095 * s, y, d], [s, 0, 0]); } }
  for (const s of [-1, 1]) if (Math.abs(x + s) < 1.95) { const a = [x + s * .07, 1.44], b = [x + s * .42, 1.86], L = Math.hypot(b[0] - a[0], b[1] - a[1]); box(WOOD, [(a[0] + b[0]) / 2, (a[1] + b[1]) / 2, 0], [.085, L + .06, .1], { M: rotZ(-Math.atan2(b[0] - a[0], b[1] - a[1])), ch: .012, along: 1 }); }
}
box(WOOD, [0, BY, 0], [4.0 - .34, .17, .16], { ch: .016, along: 0, tile: .9 });
for (const x of [-1.42, -.98, -.52, .32, .85, 1.42]) { box(IRON, [x, BY, 0], [.055, .19, .18], { ch: .006 }); for (const s of [-1, 1]) for (const d of [-.05, .05]) rivet([x, BY + d, .09 * s], [0, 0, s]); }
// Wolf heads at both ends of the beam: a flat carving with raised parts on each side
const HEAD = [[-.02, -.085], [.05, -.1], [.1, -.075], [.15, -.085], [.235, -.095], [.265, -.075], [.25, -.05], [.2, -.045], [.155, -.03], [.2, -.012], [.262, -.008], [.285, .02], [.28, .05], [.25, .062], [.2, .06], [.165, .085], [.13, .115], [.1, .12], [.06, .175], [.045, .12], [-.02, .1]];
function plate(m, poly, sx, ox, oy, th) {
  const P2 = poly.map(p => [p[0], p[1]]); const idx = P2.map((_, i) => i), ears = [], ar = (a, b, c) => (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0]);
  let guard = 0; while (idx.length > 2 && guard++ < 999) for (let i = 0; i < idx.length; i++) { const a = P2[idx[(i + idx.length - 1) % idx.length]], b = P2[idx[i]], c = P2[idx[(i + 1) % idx.length]]; if (ar(a, b, c) <= 0) continue; if (idx.some(k => { const p = P2[k]; return p !== a && p !== b && p !== c && ar(a, b, p) >= 0 && ar(b, c, p) >= 0 && ar(c, a, p) >= 0; })) continue; ears.push([idx[(i + idx.length - 1) % idx.length], idx[i], idx[(i + 1) % idx.length]]); idx.splice(i, 1); break; }
  const w = p => [ox + sx * p[0], oy + p[1]], n = P2.length, cen = [.1, .01];
  for (const s of [-1, 1]) { const v = P2.map(p => { const q = [p[0] + (cen[0] - p[0]) * .1, p[1] + (cen[1] - p[1]) * .1]; return vert([...w(q), s * th / 2], [0, 0, s], [q[0] * 1.4 + .3, q[1] * 1.4 + .3]); }); for (const e of ears) tri(m, v[e[0]], v[e[1]], v[e[2]]);
    for (let i = 0; i < n; i++) { const j = (i + 1) % n, d = [P2[j][1] - P2[i][1], -(P2[j][0] - P2[i][0])], nn = norm([sx * d[0], d[1], 0]), nb = norm([nn[0], nn[1], s]); const q = p => [p[0] + (cen[0] - p[0]) * .1, p[1] + (cen[1] - p[1]) * .1]; const A = vert([...w(q(P2[i])), s * th / 2], nb, [0, i * .1]), B = vert([...w(q(P2[j])), s * th / 2], nb, [0, i * .1 + .1]), C = vert([...w(P2[j]), s * th * .3], nn, [.05, i * .1 + .1]), D = vert([...w(P2[i]), s * th * .3], nn, [.05, i * .1]), E = vert([...w(P2[j]), 0], nn, [.1, i * .1 + .1]), F = vert([...w(P2[i]), 0], nn, [.1, i * .1]); quad(m, A, B, C, D); quad(m, D, C, E, F); } }
}
for (const s of [-1, 1]) {
  const ox = s * 1.8, O = (x, y, z) => [ox + s * (x + .02), BY + y, z]; plate(WOOD, HEAD.map(p => [p[0] + .02, p[1]]), s, ox, BY, .15);
  for (const z of [-1, 1]) {
    tube(WOOD, arc(O(.125, .062, z * .07), .03, 0, Math.PI * 2, 12, inXY), .009, { n: 6, cap: false }); tube(IRON, [O(.125, .062, z * .066), O(.125, .062, z * .088)], [.018, .01], { n: 8 });
    tube(WOOD, [O(.27, .03, z * .05), O(.22, .032, z * .077), O(.17, .03, z * .08), O(.1, .0, z * .08), O(.03, .02, z * .08)], [.008, .012, .013, .013, .008], { n: 6 }); tube(WOOD, arc(O(.05, -.03, z * .075), .034, -.5, 4.6, 12, inXY), [...Array(13)].map((_, i) => .012 - i * .0006), { n: 6 });
    for (const [x, y, l] of [[.245, -.008, -.03], [.215, -.012, -.02], [.19, -.016, -.018], [.24, -.052, .024], [.21, -.048, .018]]) tube(BONE, [O(x, y, z * .045), O(x + .004, y + l, z * .048)], [.009, .001], { n: 5 });
  }
}
// Cords and charms on the flame side
for (const x of [-1.3, -.72]) for (let i = 0; i < 4; i++) tube(BONE, arc([x + i * .017, BY, 0], .118, 0, Math.PI * 2, 16, (a, b) => inYZ(a * .86, b * .92)), .009, { n: 5, cap: false });
const cord = (a, b, sag, z) => Array.from({ length: 13 }, (_, i) => { const t = i / 12; return [a + (b - a) * t, 1.83 - sag * 4 * t * (1 - t), z]; });
const RUNES = { o: [[0, .1, -.5, .45], [0, .1, .5, .45], [-.5, .45, 0, .9], [.5, .45, 0, .9], [0, .1, -.4, -.5], [0, .1, .4, -.5]], r: [[-.3, -.6, -.3, .7], [-.3, .7, .3, .35], [.3, .35, -.3, .05], [-.3, .05, .35, -.6]], a: [[-.2, -.6, -.2, .7], [-.2, .7, .35, .35], [-.2, .3, .35, -.05]], d: [[-.25, -.6, -.25, .7], [-.25, .35, .3, .05], [.3, .05, -.25, -.25]], x: [[-.4, -.5, .4, .5], [-.4, .5, .4, -.5]], k: [[-.25, -.6, -.25, .7], [-.25, 0, .35, .45], [-.25, 0, .35, -.45]], t: [[0, -.6, 0, .7], [0, .7, -.4, .3], [0, .7, .4, .3]] };
function rune(m, r, c, s, M, th, side = -1) { for (const [a, b, d, e] of RUNES[r]) { const L = Math.hypot(d - a, e - b) * s, an = -Math.atan2(d - a, e - b); box(m, add(c, put(M, [(a + d) / 2 * s * -side, (b + e) / 2 * s, 0])), [th, L + th * .6, .008], { M: mm(M, rotZ(an * -side)), ch: .002 }); } }
for (const [a, b, z] of [[-1.62, -1.0, -.09], [-.92, -.28, -.09]]) {
  const c = cord(a, b, .1, z); tube(BONE, c, .006, { n: 5 });
  [2, 4, 6, 8, 10].forEach((k, i) => { const p = c[k], L = rr(.05, .14), y = p[1] - L; tube(BONE, [p, [p[0], y, z]], .0035, { n: 4 });
    if (i % 2) { box(PALE, [p[0], y - .06, z], [.062, .115, .018], { ch: .008, jit: .004, tile: .5 }); rune(DARK, 'radkx'[i], [p[0], y - .06, z - .01], .055, ident, .006); }
    else tube(PALE, Array.from({ length: 6 }, (_, j) => [p[0] + .03 * Math.sin(j / 5 * 1.5), y - j * .026, z]), [.012, .017, .016, .012, .007, .001], { n: 7 }); });
}
// The runestone
for (const [x, z, hgt, w, ry, rs] of [[-.42, .42, .88, .3, -.14, 'raa']]) {
  const y0 = .22, M = mm(rotY(ry), rotX(z < 0 ? -.05 : .04)), at = (a, b, c) => add([x, y0, z], put(M, [a, b, c])), rows = 9, cols = 14, id = [], lean = rr(-.03, .03), wob = Array.from({ length: cols }, () => rr(.92, 1.08));
  const R = t => (t < .7 ? 1 - .12 * t : (1 - .12 * .7) * Math.sqrt(Math.max(0, 1 - ((t - .7) / .3) ** 2)) * .92 + .02);
  for (let i = 0; i <= rows; i++) { const t = i / rows, q = R(t); for (let j = 0; j <= cols; j++) { const a = j / cols * Math.PI * 2, c = Math.cos(a), s = Math.sin(a), e = .55, ex = Math.sign(c) * Math.abs(c) ** e, ez = Math.sign(s) * Math.abs(s) ** e, k = wob[j % cols] * (1 + .03 * Math.sin(i * 2 + j)); const p = [ex * w / 2 * q * k + lean * t, t * hgt, ez * .075 * (.55 + .45 * q)]; id.push(vert(at(...p), norm(put(M, [c * .6 * (Math.abs(c) ** .8), t > .7 ? (t - .7) * 3 : .05, s])), [a / 6.28 * .8 + x, t * hgt / 1.1 + z])); } }
  for (let i = 0; i < rows; i++) for (let j = 0; j < cols; j++) quad(STONE, id[i * (cols + 1) + j], id[(i + 1) * (cols + 1) + j], id[(i + 1) * (cols + 1) + j + 1], id[i * (cols + 1) + j + 1]);
  [...rs].forEach((r, i) => { const n = rs.length, lo = z < 0 ? .52 : .42, yy = hgt * (.86 - (i + .5) / n * (.86 - lo)), sz = Math.min(.125, hgt * (.86 - lo) / n * .72); for (const s of [-1, 1]) rune(RUNE, r, at(lean * yy / hgt, yy, s * .078), sz, M, .013, s); });
}
// Offering bowl, cutting board, tools
lathe(DARK, [-1.7, .515, -.62], [[.0, 0], [.06, 0], [.1, .035], [.13, .08], [.135, .12], [.122, .12], [.11, .085], [.06, .05], [0, .045]]); lathe(PALE, [-1.7, .515, -.62], [[.112, .095], [0, .096]]);
for (let i = 0; i < 12; i++) { const a = i / 12 * 6.283, M = mm(rotY(-a), rotZ(.35)); box(RUNE, [-1.7 + .1225 * Math.cos(a), .515 + .062, -.62 + .1225 * Math.sin(a)], [.006, .032, .008], { M: mm(M, rotX(i % 2 ? .6 : -.6)), ch: .001 }); }
box(PALE, [1.56, .53, -.6], [.42, .026, .24], { M: rotY(.12), ch: .008, along: 0, tile: .6 }); box(IRON, [1.58, .547, -.6], [.2, .006, .03], { M: rotY(.5), ch: .001 }); box(WOOD, [1.455, .551, -.667], [.09, .018, .024], { M: rotY(.5), ch: .005 });
tube(WOOD, [[1.86, .52, .42], [1.8, 1.15, .1]], .014, { n: 7 }); box(IRON, [1.865, .56, .44], [.05, .1, .13], { ch: .012, M: rotX(-.45) });
// Spit rack at the back with hanging tools
for (const x of [.2, 1.5]) { for (const d of [-.13, .13]) tube(IRON, [[x + d, .5, .56], [x, 1.06, .56]], .011, { n: 6 }); for (const d of [-1, 1]) tube(IRON, arc([x, 1.1, .56], .038, -Math.PI / 2, -Math.PI / 2 + d * 1.5, 6, inXY), .009, { n: 6 }); }
tube(IRON, [[.08, 1.085, .56], [1.68, 1.085, .56]], .011, { n: 7 }); tube(IRON, [[.08, 1.085, .56], [.08, .98, .56], [.02, .98, .56]], .01, { n: 6 });
const hook = (x, L) => { tube(IRON, [...arc([x, 1.085, .56], .02, 2.6, -1.3, 6, inYZ), [x, 1.0, .56], [x, 1.07 - L, .56]], .0055, { n: 5 }); return 1.07 - L; };
for (const [x, k] of [[.36, 0], [.47, 1], [.58, 0], [1.24, 2], [1.32, 2], [1.4, 3]]) { const y = hook(x, .16 + .03 * k); if (k === 0) tube(IRON, arc([x + .03, y, .56], .03, Math.PI, Math.PI * 2.1, 8, inXY), [...Array(9)].map((_, i) => .0065 - i * .0005), { n: 5 }); else if (k === 1) for (const d of [-.02, 0, .02]) tube(IRON, [[x, y + .02, .56], [x + d, y, .56], [x + d, y - .08, .56]], .004, { n: 5 }); else { tube(WOOD, [[x, y + .06, .56], [x, y - .05, .56]], .009, { n: 6 }); lathe(k === 2 ? WOOD : IRON, [x, y - .1, .56], [[.002, 0], [.02, .01], [.027, .03], [.02, .052], [.002, .058]], 10); } }
// Cooking crane on the right post, and the chain for the pot
const PX = .95; tube(IRON, [[1.7, .98, -.02], [1.7, 1.8, -.02]], .017, { n: 8 }); for (const y of [1.02, 1.74]) box(IRON, [1.715, y, 0], [.06, .035, .1], { ch: .005 });
box(IRON, [(1.7 + PX - .06) / 2, 1.735, -.02], [1.7 - PX + .06, .03, .022], { ch: .004 }); tube(IRON, Array.from({ length: 12 }, (_, i) => { const t = i / 11; return [1.7 - .52 * Math.sin(t * Math.PI / 2), 1.2 + .52 * (1 - Math.cos(t * Math.PI / 2)), -.02]; }), .012, { n: 7 });
tube(IRON, Array.from({ length: 26 }, (_, i) => { const a = i / 25 * 9, r = .085 - i * .0027; return [1.52 + r * Math.cos(a), 1.6 + r * Math.sin(a), -.02]; }), .008, { n: 6 });
const link = (x, y, z, flat) => { const p = []; for (let i = 0; i <= 14; i++) { const a = i / 14 * 6.2832, u = .016 * Math.cos(a), v = .027 * Math.sin(a) + (Math.sin(a) > 0 ? .008 : -.008); p.push(flat ? [x + u, y + v, z] : [x, y + v, z + u]); } tube(IRON, p, .0058, { n: 5, cap: false }); };
for (let i = 0; i < 6; i++) link(PX, 1.7 - i * .05, -.02, i % 2); tube(IRON, [[PX, 1.42, -.02], ...arc([PX, 1.4, -.02], .025, 1.6, -2.6, 8, inXY)], .007, { n: 6 });
tube(IRON, Array.from({ length: 17 }, (_, i) => { const a = i / 16 * Math.PI; return [PX - .29 * Math.cos(a), 1.3 + .13 * Math.sin(a), -.02]; }), .008, { n: 6 });
// Strap over the middle wall, chest in the left end
for (const s of [-1, 1]) { box(IRON, [MID, .3, s * (Z + .014)], [.075, .43, .014], { ch: .003 }); for (const y of [.16, .3, .44]) rivet([MID, y, s * (Z + .02)], [0, 0, s]); box(IRON, [MID, .522, s * (Z - .13)], [.075, .014, .3], { ch: .003 }); }
for (let i = 0; i < 4; i++) box(WOOD, [X0 - .025, .145 + i * .092, 0], [.07, .088, .75], { ch: .008, along: 2 }); for (const z of [-.33, -.12, .12, .33]) { box(IRON, [X0 - .06, .285, z], [.01, .38, .04], { ch: .002 }); for (const y of [.14, .24, .42]) rivet([X0 - .064, y, z], [-1, 0, 0]); } box(IRON, [X0 - .068, .335, 0], [.022, .1, .085], { ch: .008 }); box(DARK, [X0 - .08, .33, 0], [.004, .035, .012], { ch: .001 }); box(WOOD, [X0 - .045, .47, 0], [.09, .03, .79], { ch: .008, along: 2 });

// ---- Textures, all seamless ----
const FAB = process.argv[3], OUT = process.argv[4] || HERE, fab = n => FAB && size(dec(path.join(FAB, n + '.png')), 1024, 1024), F_ST = fab('T_BaseStone2_BC'), F_ST2 = fab('T_BaseStone_BC'), F_SN = fab('T_BaseStone_N'), F_WD = FAB && dec(path.join(FAB, 'T_Wood_BC.png')), F_WN = FAB && dec(path.join(FAB, 'T_Wood_N.png'));
const pick = (t, a, b) => { const X = (a % 1 + 1) % 1 * t.w - .5, Y = (b % 1 + 1) % 1 * t.h - .5, i = Math.floor(X), j = Math.floor(Y), f = X - i, g = Y - j, q = (u, v) => ((v + t.h) % t.h * t.w + (u + t.w) % t.w) * 3, o = []; for (let k = 0; k < 3; k++) o.push((t.d[q(i, j) + k] * (1 - f) + t.d[q(i + 1, j) + k] * f) * (1 - g) + (t.d[q(i, j + 1) + k] * (1 - f) + t.d[q(i + 1, j + 1) + k] * f) * g); return o; };
const S = FAB ? 1024 : 512, grid = {}; const lat = (n, sd) => grid[n + ',' + sd] ??= Float32Array.from({ length: n * n }, () => rnd());
const noise = (x, y, nx, sd, ny = nx) => { const g = lat(256, sd), X = x * nx, Y = y * ny, i = Math.floor(X), j = Math.floor(Y), a = X - i, b = Y - j, f = a * a * (3 - 2 * a), h = b * b * (3 - 2 * b), q = (p, r) => g[((r % ny + ny) % ny) * 256 + (p % nx + nx) % nx]; return (q(i, j) * (1 - f) + q(i + 1, j) * f) * (1 - h) + (q(i, j + 1) * (1 - f) + q(i + 1, j + 1) * f) * h; };
const fbm = (x, y, n, sd, o = 5) => { let v = 0, a = .5; for (let k = 0; k < o && n <= 256; k++) { v += a * noise(x, y, n, sd + k); a *= .5; n *= 2; } return v / .97; };
const mix = (a, b, t) => a.map((v, i) => v + (b[i] - v) * t), cl = (v, a = 0, b = 1) => Math.max(a, Math.min(b, v)), ss = (a, b, v) => { v = cl((v - a) / (b - a)); return v * v * (3 - 2 * v); };
const TEX = {}, make = (name, w, h, f) => { const d = new Uint8Array(w * h * 3); for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) { const c = f(x / w, y / h); for (let k = 0; k < 3; k++) d[(y * w + x) * 3 + k] = cl(Math.round(c[k]), 0, 255) & 0xfc; } TEX[name] = { w, h, d }; };
const bump = (name, w, h, f, k) => make(name, w, h, (x, y) => { const e = 1 / w, g = 1 / h, n = norm([-(f(x + e, y) - f(x - e, y)) * k, -(f(x, y + g) - f(x, y - g)) * k, 1]); return n.map(v => 127.5 + 127.5 * v); });
const stoneH = (x, y) => fbm(x, y, 6, 1, 6) * .7 + Math.abs(fbm(x, y, 5, 10) - .5) * 1.2; make('stone', S, S, (x, y) => { const v = fbm(x, y, 8, 1, 6), big = fbm(x, y, 3, 20, 3), moss = ss(.56, .7, fbm(x, y, 5, 30)) * ss(.3, .6, fbm(x, y, 24, 40, 3)), cr = 1 - ss(0, .035, Math.abs(fbm(x, y, 5, 10) - .5)); let c = FAB ? mul(mix(pick(F_ST, x * 2, y * 2), pick(F_ST2, x * 2, y * 2), ss(.4, .7, big)), .62 + .5 * v) : mix([52, 53, 53], [122, 119, 112], cl(v * 1.25 - .1)); if (!FAB) c = mix(c, [96, 88, 76], ss(.45, .75, big) * .5); c = mul(c, 1 - cr * .3); return mix(c, [58, 64, 34], moss * .6); }); const nrm = (t, k, own, f) => make(own, own === 'knot_n' ? 512 : S, S, (x, y) => { const g = f ? f(x, y) : [0, 0], q = pick(t, x * k, y * k).map(v => v / 127.5 - 1); return norm([q[0] * 1.8 + g[0], q[1] * 1.8 + g[1], q[2]]).map(v => 127.5 + 127.5 * v); }), slope = (f, k, e = 1 / 512) => (x, y) => [-(f(x + e, y) - f(x - e, y)) * k, -(f(x, y + e) - f(x, y - e)) * k]; FAB ? nrm(F_SN, 2, 'stone_n', slope(stoneH, 5)) : bump('stone_n', S, S, stoneH, 9);
const woodH = (x, y) => { const w = fbm(x, y, 4, 50, 3), g = noise(x + w * .06, y, 64, 60, 4), h = noise(x + w * .06, y, 160, 61, 6); return g * .6 + h * .4 - (1 - ss(0, .05, Math.abs(noise(x + w * .1, y, 12, 62, 3) - .5))) * .5; }; make('wood', S, S, (x, y) => { const v = woodH(x, y), t = fbm(x, y, 3, 70, 3); return FAB ? mul(pick(F_WD, x * 2, y * 2), .78 + .45 * t) : mul(mix([44, 32, 23], [116, 90, 64], cl(v * 1.05 + .05)), .8 + .4 * t); }); FAB ? nrm(F_WN, 2, 'wood_n') : bump('wood_n', S, S, woodH, 5);
// Two strands woven around each other, carved into the posts
const knotD = (x, y) => { let best = 0; for (let s = 0; s < 3; s++) { const c = .5 + .27 * Math.sin(y * Math.PI * 4 + s * 2.094), dx = Math.abs(x - c), over = .75 + .25 * Math.cos(y * Math.PI * 4 + s * 2.094), v = (1 - ss(.055, .085, dx)) * over; best = Math.max(best, v); } const edge = Math.min(x, 1 - x); return edge < .08 ? 1 : edge < .11 ? 0 : best; }; const KH = (x, y) => knotD(x, ((y % 1) + 1) % 1) * .8 + woodH(x * .35, y) * .16;
const KW = FAB ? 512 : 256; make('knot', KW, S, (x, y) => { const v = woodH(x * .35, y), k = knotD(x, y); return mul(FAB ? pick(F_WD, x * .5, y * 2) : mix([44, 32, 23], [122, 95, 68], cl(v + .08)), .4 + .66 * ss(0, .8, k)); }); FAB ? nrm(F_WN, 1, 'knot_n', slope((x, y) => knotD(x, ((y % 1) + 1) % 1), 2.2)) : bump('knot_n', KW, S, KH, 7);
make('coal', 256, 256, (x, y) => mix([20, 18, 17], [92, 86, 80], ss(.5, .8, fbm(x, y, 12, 110))));
let total = 0; for (const k in TEX) { const t = TEX[k], up = new Uint8Array(t.d.length); for (let y = 0; y < t.h; y++) up.set(t.d.subarray(y * t.w * 3, (y + 1) * t.w * 3), (t.h - 1 - y) * t.w * 3); /* the game reads pictures from the bottom up */ const b = enc(t.w, t.h, up); total += b.length; if (!FAB || !k.startsWith('coal')) fs.writeFileSync(path.join(OUT, `hearth_${k}.png`), b); }
// hearth.bin: counts, then position, normal, uv per point, then the corners of each material's triangles
const tris = T.reduce((a, t) => a + t.length / 3, 0), out = Buffer.alloc(8 + V.length * 32 + MATS * 4 + tris * 12); let o = 0; out.writeInt32LE(V.length, 0); out.writeInt32LE(MATS, 4); o = 8; V.forEach((p, i) => { for (const v of [...p, ...N[i], ...U[i]]) { out.writeFloatLE(v, o); o += 4; } }); for (const t of T) { out.writeInt32LE(t.length, o); o += 4; for (const i of t) { out.writeInt32LE(i, o); o += 4; } }
if (!FAB) fs.writeFileSync(path.join(HERE, 'hearth.bin'), out);
const lo = [9, 9, 9], hi = [-9, -9, -9]; for (const p of V) for (let k = 0; k < 3; k++) { lo[k] = Math.min(lo[k], p[k]); hi[k] = Math.max(hi[k], p[k]); }
console.log(`${V.length} points, ${tris} triangles, size ${sub(hi, lo).map(v => v.toFixed(2))}, mesh ${out.length >> 10} KB, textures ${total >> 10} KB`);

// ---- Preview. The two fires and the pot are the game's own, so here they are only stand-ins. ----
if (process.argv[2] && process.argv[2] !== '-') {
  lathe(IRON, [PX, .93, -.02], [[0, 0], [.17, .02], [.28, .1], [.32, .2], [.29, .33], [.26, .38], [.3, .41], [.27, .41], [.24, .37], [.0, .36]], 28);
  for (const [cx, n] of [[-1, 8], [PX, 7]]) for (let i = 0; i < n; i++) { const a = i / n * 6.28 + .3; tube(WOOD, [[cx + .42 * Math.cos(a), .27, .34 * Math.sin(a)], [cx + .06 * Math.cos(a), .27 + .2, .05 * Math.sin(a)]], .04, { n: 7, capM: PALE }); }
  const Wd = 1500, Hd = 860, SSA = 2, w = Wd * SSA, h = Hd * SSA, zb = new Float32Array(w * h).fill(1e9), col = new Float32Array(w * h * 3); const eye = [-2.7, 2.35, -4.3], at = [.02, .88, 0], f = norm(sub(at, eye)), r = norm(cross([0, 1, 0], f)), u = cross(f, r), F = h * 1.32;
  for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) { const i = (y * w + x) * 3, v = 1 - Math.hypot((x / w - .5) * 1.1, y / h - .5) * .9; col[i] = .045 * v; col[i + 1] = .043 * v; col[i + 2] = .036 * v; }
  const lin = v => (v / 255) ** 2.2, tx = (n, a, b) => { const t = TEX[n], x = ((Math.floor(a * t.w) % t.w) + t.w) % t.w, y = ((Math.floor(b * t.h) % t.h) + t.h) % t.h, i = (y * t.w + x) * 3; return [t.d[i], t.d[i + 1], t.d[i + 2]]; };
  const MT = [['stone', [1, 1, 1]], ['wood', [1, 1, 1]], ['knot', [1, 1, 1]], [null, [.05, .05, .055], .5], ['coal', [1, 1, 1]], [null, [.1, .3, .4]], ['wood', [2.2, 2.05, 1.7]], ['stone', [1.25, .62, .42]], ['stone', [.1, .1, .1]], ['wood', [3, 2.8, 2.4]], [null, [.12, .03, .01]]];
  const L = [{ p: [-1, .75, -.05], c: [2.6, 1.7, 1.0], s: .25 }, { p: [-1, 1.15, 0], c: [.35, .7, 1.2], s: .3 }, { p: [PX, .5, -.15], c: [2.4, 1.15, .4], s: .2 }], sun = norm([-.5, .75, -.7]);
  const pv = V.map(p => { const d = sub(p, eye); const z = dot(d, f); return [w / 2 + dot(d, r) / z * F, h / 2 - dot(d, u) / z * F, z]; });
  const lit = (P, n, alb, spec) => { const c = [0, 0, 0], sd = Math.max(0, dot(n, sun)), up = .5 + .5 * n[1], ao = .45 + .55 * cl(P[1] / .5), E = norm(sub(eye, P)); for (let k = 0; k < 3; k++) c[k] += alb[k] * (sd * [.95, .92, .85][k] + up * ao * [.36, .38, .42][k] + .08); for (const l of L) { const d = sub(l.p, P), D = dot(d, d), q = norm(d), nd = Math.max(0, dot(n, q)) / (D + l.s), H = norm(add(q, E)), sp = Math.max(0, dot(n, H)) ** 24 * spec / (D + l.s); for (let k = 0; k < 3; k++) c[k] += l.c[k] * (alb[k] * nd * .55 + sp * .25); } const H = norm(add(sun, E)); const sp = Math.max(0, dot(n, H)) ** 30 * spec; return c.map(v => v + sp * .5); };
  T.forEach((t, m) => { const [tn, tint, spec = .06] = MT[m]; for (let q = 0; q < t.length; q += 3) {
    const [a, b, c] = [t[q], t[q + 1], t[q + 2]], A = pv[a], B = pv[b], C = pv[c], ar = (B[0] - A[0]) * (C[1] - A[1]) - (B[1] - A[1]) * (C[0] - A[0]); if (ar <= 0) continue;   // back sides are not drawn, as in the game
    const e1 = sub(V[b], V[a]), e2 = sub(V[c], V[a]), du = U[b][0] - U[a][0], dv = U[b][1] - U[a][1], eu = U[c][0] - U[a][0], ev = U[c][1] - U[a][1], dt = du * ev - eu * dv || 1e-9, Tn = norm(mul(sub(mul(e1, ev), mul(e2, dv)), 1 / dt)), Bn = norm(mul(sub(mul(e2, du), mul(e1, eu)), 1 / dt));
    for (let y = Math.max(0, Math.floor(Math.min(A[1], B[1], C[1]))); y <= Math.min(h - 1, Math.max(A[1], B[1], C[1])); y++) for (let x = Math.max(0, Math.floor(Math.min(A[0], B[0], C[0]))); x <= Math.min(w - 1, Math.max(A[0], B[0], C[0])); x++) {
      const X = x + .5, Y = y + .5, wb = ((X - A[0]) * (C[1] - A[1]) - (Y - A[1]) * (C[0] - A[0])) / ar, wc = ((B[0] - A[0]) * (Y - A[1]) - (B[1] - A[1]) * (X - A[0])) / ar, wa = 1 - wb - wc; if (wa < 0 || wb < 0 || wc < 0) continue; const iz = wa / A[2] + wb / B[2] + wc / C[2], z = 1 / iz, i = y * w + x; if (z >= zb[i]) continue; zb[i] = z;
      const ka = wa / A[2] * z, kb = wb / B[2] * z, kc = wc / C[2] * z, I = (g, k) => g[a][k] * ka + g[b][k] * kb + g[c][k] * kc, P = [I(V, 0), I(V, 1), I(V, 2)], uv = [I(U, 0), I(U, 1)]; let n = norm([I(N, 0), I(N, 1), I(N, 2)]); if (tn && tn !== 'coal') { const g = tx(tn + '_n', ...uv).map(v => v / 127.5 - 1); n = norm(add(add(mul(Tn, g[0]), mul(Bn, g[1])), mul(n, g[2]))); }
      const alb = tn ? tx(tn, ...uv).map((v, k) => lin(v) * tint[k]) : tint; let o2 = lit(P, n, alb, spec); if (m === EMBER) o2 = [.95, .2, .025]; if (m === RUNE) o2 = [.35, 1.5, 2.3]; col[i * 3] = o2[0]; col[i * 3 + 1] = o2[1]; col[i * 3 + 2] = o2[2]; } } });
  const flame = (c, hh, ww, inner, outer) => { const d = sub(c, eye), z = dot(d, f), cx = w / 2 + dot(d, r) / z * F, by = h / 2 - dot(d, u) / z * F, H = hh / z * F, Wf = ww / z * F; for (let y = Math.max(0, Math.floor(by - H)); y < by + Wf * .25; y++) for (let x = Math.floor(cx - Wf); x < cx + Wf; x++) { const i = y * w + x; if (zb[i] < z - .25) continue; const t = (by - y) / H, X = (x - cx) / Wf, nn = fbm(((X * .8 + 3) % 1 + 1) % 1, ((t * .9 - .2) % 1 + 1) % 1, 6, 120, 4) - .5, wd = .62 * Math.sqrt(cl(t * 5 + .5)) * (1 - cl(t)) ** .75, q = cl((wd - Math.abs(X + nn * .75 * (t + .25))) / .2), k = q * q * cl(1.25 - t) * cl((t + .15) * 6), g = cl(t * 1.5 - .1 + Math.abs(X) * .9); for (let j = 0; j < 3; j++) col[i * 3 + j] += k * (inner[j] * (1 - g) + outer[j] * g); } };
  flame([PX, .33, -.02], .55, .42, [3, 1.5, .35], [1.6, .45, .05]); flame([-1, .33, 0], 1.0, .5, [3.2, 1.8, .6], [.35, .8, 1.9]);
  const glow = new Float32Array(Wd * Hd * 3), img = new Float32Array(Wd * Hd * 3); for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) for (let k = 0; k < 3; k++) img[((y >> 1) * Wd + (x >> 1)) * 3 + k] += Math.min(col[(y * w + x) * 3 + k], 6) / 4; for (let i = 0; i < img.length; i++) glow[i] = Math.max(0, img[i] - 1); for (let pass = 0; pass < 3; pass++) for (const [st, len, cnt] of [[3, Wd, Hd], [Wd * 3, Hd, Wd]]) for (let l = 0; l < cnt; l++) for (let k = 0; k < 3; k++) { const b0 = (st === 3 ? l * Wd * 3 : l * 3) + k, src = Float32Array.from({ length: len }, (_, i) => glow[b0 + i * st]), R = 9; let s = 0; for (let i = -R; i < len; i++) { if (i + R < len) s += src[i + R]; if (i - R - 1 >= 0) s -= src[i - R - 1]; if (i >= 0) glow[b0 + i * st] = s / (2 * R + 1); } }
  const d = new Uint8Array(Wd * Hd * 3); for (let i = 0; i < d.length; i++) { const v = (img[i] + glow[i] * .7) * 1.25; d[i] = 255 * cl((v * (2.51 * v + .03)) / (v * (2.43 * v + .59) + .14)) ** (1 / 2.2); } fs.writeFileSync(process.argv[2], enc(Wd, Hd, d));
}
