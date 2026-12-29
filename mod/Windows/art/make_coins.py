# Draws the ten coin pictures for the Backpack, from loose coins to a wall of gold bars, plus a preview. Usage: make_coins.py <path to Edge> <preview.png>
import math, os, random, subprocess, sys, tempfile
H = os.path.dirname(os.path.abspath(__file__)); EDGE, PREVIEW = sys.argv[1:3]; W, HT = 256, 192
DEF = '''<defs>
<linearGradient id="side" x1="0" x2="1"><stop offset="0" stop-color="#6b430d"/><stop offset=".3" stop-color="#e0a02c"/><stop offset=".45" stop-color="#ffd970"/><stop offset=".7" stop-color="#b87a1a"/><stop offset="1" stop-color="#54330a"/></linearGradient>
<linearGradient id="face" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#fff0a8"/><stop offset=".45" stop-color="#f2bf45"/><stop offset="1" stop-color="#b57718"/></linearGradient>
<linearGradient id="btop" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#fff3b4"/><stop offset=".5" stop-color="#f7cb55"/><stop offset="1" stop-color="#d99c2b"/></linearGradient>
<linearGradient id="bfront" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#eab03a"/><stop offset="1" stop-color="#a96b14"/></linearGradient>
<linearGradient id="bside" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#a86c17"/><stop offset="1" stop-color="#613b0a"/></linearGradient>
<radialGradient id="heap" cx=".42" cy=".25" r=".8"><stop offset="0" stop-color="#c98d24"/><stop offset="1" stop-color="#4e300a"/></radialGradient>
<radialGradient id="ground"><stop offset="0" stop-color="#000" stop-opacity=".6"/><stop offset="1" stop-color="#000" stop-opacity="0"/></radialGradient>
</defs>'''
INK = '#3a2206'
def coin(x, y, r=19, tilt=0, t=6, dark=0):
    ry = r * .46
    s = (f'<g transform="translate({x:.1f},{y:.1f}) rotate({tilt:.0f})"><path d="M{-r},0 v{t} a{r},{ry:.1f} 0 0 0 {2*r},0 v{-t}Z" fill="url(#side)" stroke="{INK}" stroke-width="1.3"/>'
         f'<ellipse rx="{r}" ry="{ry:.1f}" fill="url(#face)" stroke="{INK}" stroke-width="1.1"/><ellipse rx="{r*.7:.1f}" ry="{ry*.68:.1f}" fill="none" stroke="#9a6414" stroke-width="1.3"/><path d="M{-r*.28:.1f},0 L0,{-ry*.42:.1f} L{r*.28:.1f},0 L0,{ry*.42:.1f}Z" fill="#a56d17"/>')
    if dark: s += f'<path d="M{-r},0 a{r},{ry:.1f} 0 0 1 {2*r},0 v{t} a{r},{ry:.1f} 0 0 1 {-2*r},0Z" fill="#2a1604" opacity="{dark:.2f}"/>'
    return s + '</g>'
def stack(x, y, n, r=19, seed=0):
    q = random.Random(seed); return ''.join(coin(x + q.uniform(-1.6, 1.6), y - i * 6.4, r) for i in range(n))
def heap(cx, base, w, h, seed, r=17):
    """A mound: coins laid from the back and the top down to the front, brighter near the top left."""
    q = random.Random(seed); prof = lambda u: h * max(0, 1 - abs(u) ** 1.7)
    pts = ' '.join(f'{cx + w*u/20:.1f},{base - prof(u/20):.1f}' for u in range(-20, 21)); out = [f'<polygon points="{pts}" fill="url(#heap)"/>']; c = []
    rows = max(2, int(h / 8))
    for j in range(rows + 1):
        f = 1 - j / rows; half = w * (1 - f) ** (1 / 1.7) if f < 1 else 0; n = max(1, int(half * 2 / (r * 1.25)))
        for i in range(n):
            u = 0 if n == 1 else -1 + 2 * i / (n - 1); c.append((base - h * f + 7 * (1 - u * u) + q.uniform(-3, 3), cx + u * half * .95 + q.uniform(-4, 4), u))
    for y, x, u in sorted(c): out.append(coin(x, y, r + q.uniform(-1, 1.5), u * 24 + q.uniform(-16, 16), 5, max(0, .12 + u * .22)))
    return ''.join(out)
def bar(x, y, w=62, h=22, dx=20, dy=13):
    """An ingot, front bottom left corner at x,y."""
    s = 6; P = lambda *p: ' '.join(f'{a:.1f},{b:.1f}' for a, b in p); st = f'stroke="{INK}" stroke-width="1.4" stroke-linejoin="round"'
    A, B, C, D = (x, y), (x + w, y), (x + w - s, y - h), (x + s, y - h); E, F, G = (x + w + dx, y - dy), (x + w - s + dx - 2, y - h - dy + 2), (x + s + dx - 2, y - h - dy + 2)
    return (f'<polygon points="{P(B, E, F, C)}" fill="url(#bside)" {st}/><polygon points="{P(A, B, C, D)}" fill="url(#bfront)" {st}/><polygon points="{P(D, C, F, G)}" fill="url(#btop)" {st}/>'
            f'<path d="M{x+s+2},{y-h+1.6} H{x+w-s-2}" stroke="#fff6c8" stroke-width="1.6" opacity=".9"/><rect x="{x+w*.3:.1f}" y="{y-h*.68:.1f}" width="{w*.4:.1f}" height="{h*.4:.1f}" rx="2" fill="none" stroke="#7d4e0e" stroke-width="1.5"/>')
def wall(x, y, n, w=62, h=22):
    return ''.join(bar(x + (w + 3) * i + (w + 3) / 2 * k, y - (h + 1) * k, w, h) for k in range(n) for i in reversed(range(n - k)))
def glint(x, y, r): return f'<path d="M{x},{y-r} Q{x},{y} {x+r},{y} Q{x},{y} {x},{y+r} Q{x},{y} {x-r},{y} Q{x},{y} {x},{y-r}Z" fill="#fffbe0"/>'
def loose(*p): return ''.join(coin(*c) for c in p)
T = [
    (60, loose((108, 150, 22, -6), (152, 156, 22, 8), (126, 170, 22, 0))),
    (76, stack(112, 160, 5, 23, 1) + loose((160, 164, 23, 5), (142, 176, 23, -4))),
    (92, stack(128, 146, 9, 22, 2) + stack(88, 160, 6, 22, 3) + stack(162, 164, 4, 22, 4) + loose((122, 178, 22, 3))),
    (112, stack(104, 142, 12, 21, 5) + stack(150, 142, 15, 21, 6) + stack(70, 158, 7, 21, 7) + stack(126, 162, 10, 21, 8) + stack(180, 160, 8, 21, 9) + loose((92, 178, 21, -4), (158, 178, 21, 5))),
    (108, heap(128, 176, 92, 66, 10)),
    (120, heap(128, 178, 110, 104, 11) + glint(108, 88, 11)),
    (126, stack(60, 142, 11, 18, 12) + stack(198, 142, 13, 18, 13) + heap(128, 180, 120, 142, 14, 16) + stack(40, 178, 5, 18, 15) + stack(218, 178, 4, 18, 16) + glint(112, 58, 13) + glint(182, 118, 9)),
    (126, heap(128, 170, 118, 108, 17, 16) + wall(56, 184, 2, 64, 24) + stack(218, 180, 6, 17, 18) + loose((34, 180, 17, -5)) + glint(94, 122, 12)),
    (126, heap(128, 164, 120, 90, 19, 16) + wall(22, 184, 3, 62, 26) + stack(232, 182, 5, 15, 20) + glint(88, 98, 13) + glint(182, 146, 9)),
    (127, heap(128, 160, 124, 110, 21, 15) + wall(8, 186, 4, 53, 31) + glint(84, 62, 14) + glint(150, 92, 10) + glint(202, 130, 10)),
]
S = '<style>html,body{margin:0;background:transparent;overflow:hidden}svg{display:block}</style>'
def shot(html, out, w, h):
    f = os.path.join(tempfile.gettempdir(), 'blunder_' + os.path.basename(out) + '.html'); open(f, 'w', encoding='utf8').write(html)
    subprocess.run([EDGE, '--headless=new', '--disable-gpu', '--hide-scrollbars', '--force-device-scale-factor=1', '--default-background-color=00000000', f'--window-size={w},{h}', '--user-data-dir=' + os.path.join(tempfile.gettempdir(), 'avalonclock_edge'), '--screenshot=' + out, 'file:///' + f.replace('\\', '/')], check=True, capture_output=True, timeout=90)
for i, (g, b) in enumerate(T): shot(S + f'<svg xmlns="http://www.w3.org/2000/svg" width="{W}" height="{HT}" viewBox="-8 0 272 204">{DEF}<ellipse cx="128" cy="180" rx="{g}" ry="12" fill="url(#ground)"/>{b}</svg>', os.path.join(H, f'coins{i+1}.png'), W, HT)
u = 'file:///' + H.replace('\\', '/') + '/'
cells = ''.join(f'<img src="{u}coins{i+1}.png" style="position:absolute;left:{i%5*266+6}px;top:{i//5*200+4}px"><img src="{u}coins{i+1}.png" width="112" style="position:absolute;left:{i*132+10}px;top:416px">' for i in range(10))
shot(f'<body style="margin:0;background:#0b0b0d">{cells}', PREVIEW, 1340, 510)
