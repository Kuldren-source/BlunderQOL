# Draws the pictures for the BlunderQOL page, plus a preview. Usage: make_hall.py <path to Edge> <preview.png>
import base64, glob, os, subprocess, sys, tempfile
H = os.path.dirname(os.path.abspath(__file__)); EDGE, PREVIEW = sys.argv[1:3]
DEF = '''<defs><linearGradient id="b" x1="0" y1="0" x2=".5" y2="1"><stop offset="0" stop-color="#fbe3a6"/><stop offset=".45" stop-color="#c79a4e"/><stop offset="1" stop-color="#6b4a22"/></linearGradient>
<linearGradient id="d" x1="0" y1="0" x2=".5" y2="1"><stop offset="0" stop-color="#6e5a3a"/><stop offset="1" stop-color="#2c2114"/></linearGradient>
<radialGradient id="k" cx=".5" cy=".4" r=".7"><stop offset="0" stop-color="#2b221a"/><stop offset="1" stop-color="#0b0806"/></radialGradient>
<radialGradient id="g"><stop offset="0" stop-color="#ffd98a" stop-opacity=".75"/><stop offset=".5" stop-color="#e79a35" stop-opacity=".25"/><stop offset="1" stop-color="#e79a35" stop-opacity="0"/></radialGradient>
<filter id="w" x="-10%" y="-10%" width="120%" height="120%"><feTurbulence type="fractalNoise" baseFrequency=".05 .07" numOctaves="4" seed="4" result="n"/><feColorMatrix in="n" values="0 0 0 0 0  0 0 0 0 0  0 0 0 0 0  0 0 0 -2.4 1.35" result="s"/><feComposite in="s" in2="SourceAlpha" operator="in" result="m"/><feBlend in="SourceGraphic" in2="m" mode="multiply" result="o"/><feDropShadow in="o" dx="0" dy="2" stdDeviation="2" flood-color="#000" flood-opacity=".9"/></filter></defs>'''
F = lambda d, x='': f'<path d="{d}" fill="url(#b)" stroke="#150d06" stroke-width="2" stroke-linejoin="round" {x}/>'
C = lambda d, w=2.5: f'<path d="{d}" fill="none" stroke="#1a120a" stroke-width="{w}" stroke-linecap="round" stroke-linejoin="round"/>'
D = lambda d: f'<path d="{d}" fill="#120c07"/>'
L = lambda d, w=6: f'<path d="{d}" fill="none" stroke="#150d06" stroke-width="{w+3}" stroke-linecap="round" stroke-linejoin="round"/><path d="{d}" fill="none" stroke="url(#b)" stroke-width="{w}" stroke-linecap="round" stroke-linejoin="round"/>'
T = lambda a, s: f'<g transform="rotate({a} 64 64)">{s}</g>'
SWORD = F('M64,2 L70,14 V82 H58 V14Z') + C('M64,14 V78', 1.6) + F('M42,80 C50,85 78,85 86,80 L88,89 C78,93 50,93 40,89Z') + F('M60,90 H68 V112 H60Z') + F('M64,110 A7,7 0 1 0 64.1,110Z')
A = {
 'travel': F('M50,22 L64,8 L78,22 L82,96 H46Z') + C('M56,38 L64,30 L72,38 M56,52 L64,44 L72,52 M64,30 V74', 3) + F('M30,98 C44,90 84,90 98,98 L104,112 H24Z') + F('M24,70 L32,58 L38,92 H22Z M104,70 L96,58 L90,92 H106Z'),
 'windows': F('M42,36 C42,14 86,14 86,36 L78,38 C78,24 50,24 50,38Z') + F('M32,40 C44,30 84,30 96,40 L102,100 C96,114 32,114 26,100Z') + F('M34,40 C46,34 82,34 94,40 L92,66 C78,76 50,76 36,66Z') + F('M56,62 H72 V82 H56Z') + D('M61,68 H67 V76 H61Z') + C('M32,92 C50,100 78,100 96,92'),
 'sell': ''.join(F(f'M{x-22},{y} C{x-22},{y-9} {x+22},{y-9} {x+22},{y} V{y+9} C{x+22},{y+18} {x-22},{y+18} {x-22},{y+9}Z') + C(f'M{x-22},{y} C{x-22},{y+9} {x+22},{y+9} {x+22},{y}', 1.8) for x, y in ((42, 94), (42, 80), (42, 66), (88, 94), (88, 80), (64, 48), (64, 34))),
 'hunt': F('M8,64 C30,30 98,30 120,64 C98,98 30,98 8,64Z') + D('M20,64 C38,42 90,42 108,64 C90,86 38,86 20,64Z') + F('M64,42 A22,22 0 1 0 64.1,42Z') + D('M64,46 C71,56 71,72 64,82 C57,72 57,56 64,46Z') + L('M64,26 V12 M36,31 L28,18 M92,31 L100,18', 4),
 'quests': F('M34,20 H94 V104 H34Z') + F('M28,12 H100 A8,8 0 0 1 100,28 H28 A8,8 0 0 1 28,12Z') + F('M28,98 H100 A8,8 0 0 1 100,114 H28 A8,8 0 0 1 28,98Z') + C('M46,42 H82 M46,54 H82 M46,66 H70') + F('M76,66 L90,78 L80,96 L64,86Z') + D('M77,75 L82,79 L78,86 L72,82Z'),
 'portrait': F('M64,10 C36,12 26,38 28,64 L32,98 L52,116 L64,106 L76,116 L96,98 L100,64 C102,38 92,12 64,10Z') + F('M60,10 H68 V58 H60Z') + D('M34,58 L58,64 V73 L36,69Z M94,58 L70,64 V73 L92,69Z') + C('M64,74 V104 M46,84 V98 M54,86 V104 M74,86 V104 M82,84 V98'),
 'xp': F('M66,6 C70,30 98,44 96,78 C95,102 80,118 63,118 C44,118 31,102 32,82 C33,64 46,60 46,42 C56,50 58,58 58,66 C68,52 70,28 66,6Z') + D('M64,64 C68,78 80,82 78,96 C77,106 70,110 63,110 C54,110 49,104 50,95 C51,86 62,82 64,64Z') + F('M63,88 C66,95 71,97 70,103 C68,109 58,109 57,103 C56,97 62,95 63,88Z'),
 'clock': F('M64,8 A56,56 0 1 0 64.1,8Z M64,20 A44,44 0 1 1 63.9,20Z', 'fill-rule="evenodd"') + F('M64,24 L72,56 L104,64 L72,72 L64,104 L56,72 L24,64 L56,56Z') + C('M64,30 V98 M30,64 H98', 1.6) + D('M64,57 A7,7 0 1 0 64.1,57Z') + F('M60,2 H68 V14 H60Z M60,114 H68 V126 H60Z M2,60 H14 V68 H2Z M114,60 H126 V68 H114Z'),
 'combat': T(-42, SWORD) + T(42, SWORD),
 'bow': F('M64,10 A54,54 0 1 0 64.1,10Z M64,21 A43,43 0 1 1 63.9,21Z', 'fill-rule="evenodd"') + ''.join(T(a, F('M60,-2 H68 V16 L64,22 L60,16Z')) for a in (0, 90, 180, 270)) + T(45, L('M64,34 V98', 4) + F('M64,18 L74,42 L64,37 L54,42Z') + F('M64,84 L74,92 V106 L64,98 L54,106 V92Z')),
 'house': F('M64,16 L118,62 H104 V114 H76 V82 H52 V114 H24 V62 H10Z'),
 'loot': F('M16,60 C16,20 112,20 112,60Z') + F('M14,62 H114 V110 H14Z') + C('M34,32 V60 M94,32 V60 M34,62 V110 M94,62 V110', 4) + F('M52,52 H76 V80 L64,88 L52,80Z') + D('M64,62 A5,5 0 1 1 63.9,62Z M61,70 H67 V80 H61Z'),
 'gather': T(-40, F('M60,30 H68 V122 H60Z') + F('M8,44 C30,12 98,12 120,44 C98,30 78,28 74,34 H54 C50,28 30,30 8,44Z')) + T(40, F('M60,14 H68 V122 H60Z') + F('M68,16 C84,10 100,12 108,20 C112,34 110,48 102,58 C92,48 80,44 68,46Z')),
 'keys': T(40, F('M64,4 A24,24 0 1 0 64.1,4Z M64,16 A12,12 0 1 1 63.9,16Z', 'fill-rule="evenodd"') + F('M59,50 H69 V122 H59Z') + F('M69,96 H86 V104 H78 V110 H86 V118 H69Z') + F('M54,50 H74 V58 H54Z')),
}
R = lambda r: f'M64,{64-r} A{r},{r} 0 1 0 64.1,{64-r}Z'
cat = 'data:image/webp;base64,' + base64.b64encode(open(os.path.join(H, 'cat.webp'), 'rb').read()).decode()
W = {  # name: width, height, svg inside a box of that size
 'hall_medal': (160, 160, '<g transform="translate(16,16)">' + ''.join(T(a, F('M64,-10 L70,6 H58Z')) for a in (0, 90, 180, 270)) + ''.join(T(a, F('M64,-4 L68,5 H60Z')) for a in (45, 135, 225, 315)) + f'<path d="{R(60)}" fill="url(#k)" stroke="#150d06" stroke-width="2"/>' + f'<path d="{R(60)}" fill="none" stroke="url(#b)" stroke-width="7"/><path d="{R(52)}" fill="none" stroke="url(#d)" stroke-width="3"/></g>', 1),
 'hall_on': (64, 64, '<circle cx="32" cy="32" r="31" fill="url(#g)"/><g transform="translate(32,32)"><path d="M0,-20 L20,0 L0,20 L-20,0Z" fill="#0d0906" stroke="url(#b)" stroke-width="3.5"/><path d="M0,-12 L12,0 L0,12 L-12,0Z" fill="#ffdf94"/><path d="M0,-12 L12,0 L0,0Z M0,12 L-12,0 L0,0Z" fill="#fff4cf"/></g>', 0),
 'hall_off': (64, 64, '<g transform="translate(32,32)"><path d="M0,-20 L20,0 L0,20 L-20,0Z" fill="#0d0906" stroke="url(#d)" stroke-width="3.5"/><path d="M0,-10 L10,0 L0,10 L-10,0Z" fill="none" stroke="#3a2c1b" stroke-width="1.5"/></g>', 0),
 'hall_knob': (64, 64, '<circle cx="32" cy="32" r="30" fill="url(#g)"/><g transform="translate(32,32)"><path d="M0,-22 L11,0 L0,22 L-11,0Z" fill="url(#b)" stroke="#150d06" stroke-width="2"/><path d="M0,-12 L5,0 L0,12 L-5,0Z" fill="#fff0c4"/></g>', 0),
 'hall_fill': (256, 16, '<defs><linearGradient id="f"><stop offset="0" stop-color="#5a3512"/><stop offset=".7" stop-color="#c98a35"/><stop offset="1" stop-color="#ffe09a"/></linearGradient><linearGradient id="v" x2="0" y2="1"><stop offset="0" stop-color="#fff" stop-opacity=".35"/><stop offset=".5" stop-color="#fff" stop-opacity="0"/><stop offset="1" stop-color="#000" stop-opacity=".45"/></linearGradient></defs><rect width="256" height="16" fill="url(#f)"/><rect width="256" height="16" fill="url(#v)"/>', 0),
 'hall_row': (512, 32, '<defs><linearGradient id="f"><stop offset="0" stop-color="#e0a95a" stop-opacity="0"/><stop offset=".12" stop-color="#e0a95a" stop-opacity=".95"/><stop offset=".7" stop-color="#b9833c" stop-opacity=".45"/><stop offset="1" stop-color="#b9833c" stop-opacity="0"/></linearGradient></defs><rect width="512" height="32" fill="url(#f)"/>', 0),
 'hall_crest': (512, 256, '<circle cx="256" cy="128" r="126" fill="url(#g)"/><g filter="url(#w)">' + ''.join(f'<g transform="translate(256,0) scale({s},1)">' + ''.join(F(f'M60,{118+i*13} C{120+l*.4},{96+i*13-l*.18} {90+l*.8},{74+i*17} {100+l},{58+i*24} C{98+l*.9},{98+i*17} {60+l*.6},{128+i*13} 58,{134+i*13}Z') for i, l in enumerate((140, 112, 80, 48))) + '</g>' for s in (1, -1)) + f'<circle cx="256" cy="130" r="82" fill="url(#k)" stroke="#150d06" stroke-width="3"/><circle cx="256" cy="130" r="82" fill="none" stroke="url(#b)" stroke-width="9"/><circle cx="256" cy="130" r="72" fill="none" stroke="url(#d)" stroke-width="3"/></g><filter id="au" color-interpolation-filters="sRGB"><feColorMatrix values="1.05 .55 .55 0 0  .74 .6 .6 0 0  .32 .55 .55 0 0  0 0 0 1 0"/></filter><image href="{cat}" x="191" y="70" width="130" height="118" filter="url(#au)"/>', 0),
}
S = '<style>html,body{margin:0;background:transparent;overflow:hidden}svg{display:block}</style>'
def shot(html, out, w, h):
    f = os.path.join(tempfile.gettempdir(), 'blunder_' + os.path.basename(out) + '.html'); open(f, 'w', encoding='utf8').write(html)
    subprocess.run([EDGE, '--headless=new', '--disable-gpu', '--hide-scrollbars', '--force-device-scale-factor=1', '--default-background-color=00000000', f'--window-size={w},{h}', '--user-data-dir=' + os.path.join(tempfile.gettempdir(), 'blunder_edge'), '--screenshot=' + out, 'file:///' + f.replace('\\', '/')], check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
made = []; at = {n: H for n in A}
for f in glob.glob(os.path.join(H, '..', '..', '*', 'art', 'extra.py')): exec(open(f, encoding='utf8').read())      # icons for optional parts
for n, b in A.items():
    p = os.path.join(at[n], f'hall_{n}.png'); made.append(p)
    shot(S + f'<svg xmlns="http://www.w3.org/2000/svg" width="128" height="128" viewBox="-6 -6 140 140">{DEF}<g filter="url(#w)">{b}</g></svg>', p, 128, 128)
for n, (w, h, b, worn) in W.items():
    p = os.path.join(H, n + '.png'); made.append(p)
    # Windows won't open a tiny window, so small pictures are drawn in the corner of a larger one and cut out by the browser's own size flag
    shot(S + f'<svg xmlns="http://www.w3.org/2000/svg" width="{w}" height="{h}" viewBox="0 0 {w} {h}">{DEF}{"<g filter=%surl(#w)%s>" % (chr(34), chr(34)) + b + "</g>" if worn else b}</svg>', p, w, h)
shot('<body style="margin:0;background:#14100d">' + ''.join(f'<img src="file:///{os.path.abspath(p).replace(chr(92), "/")}" style="margin:8px">' for p in made), PREVIEW, 1010, 760)
