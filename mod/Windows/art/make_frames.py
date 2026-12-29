# Draws the window art: smoky backdrop, worn bronze frame, slots, title divider and the glow behind an open tab. Usage: make_frames.py <path to Edge> <preview.png>
import math, os, subprocess, sys, tempfile
H = os.path.dirname(os.path.abspath(__file__)); EDGE, PREVIEW = sys.argv[1:3]
DEF = '''<defs>
<linearGradient id="br" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#d9bf8a"/><stop offset=".5" stop-color="#9a7a48"/><stop offset="1" stop-color="#5b4526"/></linearGradient>
<linearGradient id="fade" x1="0" x2="1"><stop offset="0" stop-color="#b8965a" stop-opacity="0"/><stop offset=".18" stop-color="#b8965a" stop-opacity=".8"/><stop offset=".5" stop-color="#e6cf9c"/><stop offset=".82" stop-color="#b8965a" stop-opacity=".8"/><stop offset="1" stop-color="#b8965a" stop-opacity="0"/></linearGradient>
<radialGradient id="base" cx=".5" cy=".38" r=".85"><stop offset="0" stop-color="#1d1814"/><stop offset=".55" stop-color="#100d0b"/><stop offset="1" stop-color="#050404"/></radialGradient>
<radialGradient id="well"><stop offset="0" stop-color="#1e1915"/><stop offset="1" stop-color="#0a0807"/></radialGradient>
<radialGradient id="ember" cx=".5" cy="1" r=".9" gradientTransform="translate(.5 1) scale(1 .95) translate(-.5 -1)"><stop offset="0" stop-color="#e89a45" stop-opacity=".62"/><stop offset=".4" stop-color="#a9551f" stop-opacity=".28"/><stop offset="1" stop-color="#7a3512" stop-opacity="0"/></radialGradient>
<filter id="worn" x="-10%" y="-10%" width="120%" height="120%"><feTurbulence type="fractalNoise" baseFrequency=".11 .15" numOctaves="4" seed="5" result="n"/><feColorMatrix in="n" values="0 0 0 0 0  0 0 0 0 0  0 0 0 0 0  0 0 0 -4 3.1" result="m"/><feComposite in="SourceGraphic" in2="m" operator="in" result="a"/><feComponentTransfer in="SourceGraphic" result="b"><feFuncA type="linear" slope=".5"/></feComponentTransfer><feMerge><feMergeNode in="b"/><feMergeNode in="a"/></feMerge></filter>
<filter id="smoke" x="0" y="0" width="100%" height="100%"><feTurbulence type="fractalNoise" baseFrequency=".0045 .007" numOctaves="5" seed="23"/><feColorMatrix values="0 0 0 0 .46  0 0 0 0 .36  0 0 0 0 .26  1.7 0 0 0 -.68"/></filter>
<filter id="grain" x="0" y="0" width="100%" height="100%"><feTurbulence type="fractalNoise" baseFrequency=".7" numOctaves="2" seed="3"/><feColorMatrix values="0 0 0 0 .8  0 0 0 0 .7  0 0 0 0 .55  0 .55 0 0 -.25"/></filter>
<filter id="sh" x="-20%" y="-20%" width="140%" height="140%"><feDropShadow dx="0" dy="1" stdDeviation="2" flood-color="#000" flood-opacity=".9"/></filter>
</defs>'''
def dia(x, y, w, h): return f'M{x-w},{y} L{x},{y-h} L{x+w},{y} L{x},{y+h}Z'
def smoke(w, h): return f'<rect width="{w}" height="{h}" fill="url(#base)"/><rect width="{w}" height="{h}" filter="url(#smoke)" opacity=".42"/><rect width="{w}" height="{h}" filter="url(#grain)" opacity=".10"/>'
N = 400
def corner():      # drawn for the top left, then mirrored
    p = 'M14,118 V46 Q14,14 46,14 H118'
    return (f'<path d="{p}" fill="none" stroke="#000" stroke-width="7" opacity=".7"/><path d="{p}" fill="none" stroke="url(#br)" stroke-width="3.4"/>'
            '<path d="M28,112 V60 C28,40 40,28 60,28 H112" fill="none" stroke="#8d7044" stroke-width="1.8"/>'
            # an interlaced knot, after the game's Arthurian ornament
            '<path d="M30,84 C52,84 62,72 62,54 C62,40 50,34 42,42 C34,50 40,62 54,62 C72,62 84,52 84,30" fill="none" stroke="#000" stroke-width="8" opacity=".75"/>'
            '<path d="M30,84 C52,84 62,72 62,54 C62,40 50,34 42,42 C34,50 40,62 54,62 C72,62 84,52 84,30" fill="none" stroke="url(#br)" stroke-width="4.4"/>'
            '<path d="M30,84 C52,84 62,72 62,54 C62,40 50,34 42,42 C34,50 40,62 54,62 C72,62 84,52 84,30" fill="none" stroke="#f0dcae" stroke-width="1" opacity=".55"/>'
            f'<path d="{dia(18,18,10,10)}" fill="url(#br)" stroke="#120c06" stroke-width="2"/><path d="{dia(14,124,4,13)} {dia(124,14,13,4)}" fill="url(#br)"/>')
def frame():
    e = f'<path d="M118,14 H{N-118} M118,{N-14} H{N-118} M14,118 V{N-118} M{N-14},118 V{N-118}"'
    s = e + ' stroke="#000" stroke-width="7" opacity=".7"/>' + e + ' stroke="#94764a" stroke-width="3"/>'
    s += f'<path d="M112,28 H{N-112} M112,{N-28} H{N-112} M28,112 V{N-112} M{N-28},112 V{N-112}" stroke="#5d4a2e" stroke-width="1.6"/>'
    return s + '<g filter="url(#worn)">' + ''.join(f'<g transform="{t}">{corner()}</g>' for t in ('', f'translate({N},0) scale(-1,1)', f'translate(0,{N}) scale(1,-1)', f'translate({N},{N}) scale(-1,-1)')) + '</g>'
B = 128
slot = (f'<rect x="3" y="3" width="{B-6}" height="{B-6}" fill="url(#well)" opacity=".94"/><rect x="2" y="2" width="{B-4}" height="{B-4}" fill="none" stroke="#040302" stroke-width="4"/><rect x="5" y="5" width="{B-10}" height="{B-10}" fill="none" stroke="#6b5636" stroke-width="2"/><rect x="8" y="8" width="{B-16}" height="{B-16}" fill="none" stroke="#000" stroke-width="2" opacity=".6"/>'
        + ''.join(f'<path transform="{t}" d="M5,24 V5 H24" fill="none" stroke="#a08558" stroke-width="2.4"/>' for t in ('', f'translate({B},0) scale(-1,1)', f'translate(0,{B}) scale(1,-1)', f'translate({B},{B}) scale(-1,-1)')))
title = (f'<g filter="url(#sh)"><rect x="0" y="19" width="1200" height="2" fill="url(#fade)"/><rect x="180" y="25" width="840" height="1" fill="url(#fade)" opacity=".55"/><g filter="url(#worn)"><path d="{dia(600,21,26,11)}" fill="url(#br)"/><path d="{dia(600,21,13,5)}" fill="#1a120a"/><path d="{dia(556,20,9,4)} {dia(644,20,9,4)}" fill="url(#br)"/></g></g>')
tab = '<rect width="256" height="64" fill="url(#ember)"/><rect x="12" y="60" width="232" height="2.5" fill="url(#fade)"/>'
S = '<style>html,body{margin:0;background:transparent;overflow:hidden}svg{display:block}</style>'
def shot(html, out, w, h):
    f = os.path.join(tempfile.gettempdir(), 'blunder_' + os.path.basename(out) + '.html'); open(f, 'w', encoding='utf8').write(html)
    subprocess.run([EDGE, '--headless=new', '--disable-gpu', '--hide-scrollbars', '--force-device-scale-factor=1', '--default-background-color=00000000', f'--window-size={w},{h}', '--user-data-dir=' + os.path.join(tempfile.gettempdir(), 'avalonclock_edge'), '--screenshot=' + out, 'file:///' + f.replace('\\', '/')], check=True, capture_output=True, timeout=90)
for n, w, h, b in (('ui_smoke', 900, 1000, smoke(900, 1000)), ('ui_frame', N, N, frame()), ('ui_slot', B, B, slot), ('ui_title', 1200, 40, title), ('ui_tab', 256, 64, tab)):
    shot(S + f'<svg xmlns="http://www.w3.org/2000/svg" width="{w}" height="{h}" viewBox="0 0 {w} {h}">{DEF}{b}</svg>', os.path.join(H, n + '.png'), w, h)
# A mock of two windows, put together the way the mod does it.
u = 'file:///' + H.replace('\\', '/') + '/'
def box(x, y, w, h, extra='', inner=''): return f'<div style="position:absolute;left:{x}px;top:{y}px;width:{w}px;height:{h}px;box-sizing:border-box;border:15px solid transparent;border-image:url({u}ui_slot.png) 30 fill;{extra}"></div>{inner}'
def txt(x, y, w, s, size, c='#ded4bd', a='left', sp=0): return f'<div style="position:absolute;left:{x}px;top:{y}px;width:{w}px;text-align:{a};font:{size}px Cinzel,Constantia,Georgia,serif;letter-spacing:{sp}px;color:{c};text-shadow:0 1px 3px #000">{s}</div>'
def win(x, y, w, h, name, body): return f'<div style="position:absolute;left:{x}px;top:{y}px;width:{w}px;height:{h}px"><img src="{u}ui_smoke.png" style="position:absolute;width:{w}px;height:{h}px;opacity:.97"><div style="position:absolute;left:-6px;top:-6px;width:{w+12}px;height:{h+12}px;box-sizing:border-box;border:62px solid transparent;border-image:url({u}ui_frame.png) 124"></div>{txt(44,14,300,name,25,"#d6b36e",sp=2)}<img src="{u}ui_title.png" style="position:absolute;left:20px;top:42px;width:{w-40}px;height:20px">{body}</div>'
def tabs(x, y, names): return ''.join((f'<img src="{u}ui_tab.png" style="position:absolute;left:{x+i*104}px;top:{y}px;width:98px;height:32px">' if i == 0 else '') + txt(x+i*104, y+6, 98, n, 16, '#e8cf98' if i == 0 else '#8f8470', 'center') for i, n in enumerate(names))
cols = ['#7a7a7a', '#5fae5a', '#4a86d8', '#b9812f', '#7a7a7a']
grid = ''.join(box(24+i%8*68, 108+i//8*68, 64, 64) + (f'<div style="position:absolute;left:{28+i%8*68}px;top:{112+i//8*68}px;width:56px;height:56px;background:linear-gradient(0deg,{cols[i*7%5]}99,transparent 70%)"></div>' if i < 29 else '') for i in range(48))
rows = ''.join(txt(24, 80+i*47, 200, n, 17) + txt(300, 80+i*47, 160, f'{v} / 100', 16, '#b9ab8d', 'right') + f'<div style="position:absolute;left:24px;top:{106+i*47}px;width:436px;height:8px;background:#000a"><div style="width:{v}%;height:8px;background:linear-gradient(#e2b765,#8d5f22)"></div></div>' for i, (n, v) in enumerate((('One-Handed', 34), ('Archery', 52), ('Sneak', 21), ('Magic', 12), ('Alchemy', 8), ('Athletics', 40), ('Theft', 17), ('Shield', 5), ('Cooking', 9))))
shot(f'<body style="margin:0;background:linear-gradient(120deg,#5c6558,#39342c 60%,#1f262c)">{win(30,30,590,560,"Backpack",tabs(24,64,["All","Weapons","Armor","Supplies","Books"])+grid)}{win(660,30,490,560,"Skills",rows)}', PREVIEW, 1190, 625)
