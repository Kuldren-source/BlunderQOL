# Draws the pictures shown in empty gear slots, plus a preview. Usage: make_slots.py <path to Edge> <preview.png>
import os, subprocess, sys, tempfile
H = os.path.dirname(os.path.abspath(__file__)); EDGE, PREVIEW = sys.argv[1:3]
DEF = '''<defs><linearGradient id="b" x1="0" y1="0" x2=".6" y2="1"><stop offset="0" stop-color="#b79a68"/><stop offset=".5" stop-color="#7d6440"/><stop offset="1" stop-color="#43331f"/></linearGradient>
<filter id="w" x="-5%" y="-5%" width="110%" height="110%"><feTurbulence type="fractalNoise" baseFrequency=".06 .08" numOctaves="4" seed="9" result="n"/><feColorMatrix in="n" values="0 0 0 0 0  0 0 0 0 0  0 0 0 0 0  0 0 0 -4 3" result="m"/><feComposite in="SourceGraphic" in2="m" operator="in" result="a"/><feComponentTransfer in="SourceGraphic" result="c"><feFuncA type="linear" slope=".62"/></feComponentTransfer><feMerge><feMergeNode in="c"/><feMergeNode in="a"/></feMerge></filter></defs>'''
F = lambda d: f'<path d="{d}" fill="url(#b)" stroke="#1a120a" stroke-width="2" stroke-linejoin="round"/>'          # a metal piece
C = lambda d, w=2.5: f'<path d="{d}" fill="none" stroke="#1a120a" stroke-width="{w}" stroke-linecap="round" stroke-linejoin="round"/>'      # an engraved line
D = lambda d: f'<path d="{d}" fill="#120c07"/>'          # a dark opening
L = lambda d, w=6: f'<path d="{d}" fill="none" stroke="#1a120a" stroke-width="{w+3}" stroke-linecap="round"/><path d="{d}" fill="none" stroke="url(#b)" stroke-width="{w}" stroke-linecap="round"/>'
def both(s): return s + f'<g transform="translate(128,0) scale(-1,1)">{s}</g>'
A = {
 'helmet': F('M64,14 C36,16 26,40 28,66 L32,98 L52,114 L64,106 L76,114 L96,98 L100,66 C102,40 92,16 64,14Z') + F('M60,14 H68 V60 H60Z') + D('M34,58 L58,64 V72 L36,68Z M94,58 L70,64 V72 L92,68Z') + C('M64,74 V104 M46,82 V96 M54,85 V101 M74,85 V101 M82,82 V96'),
 'amulet': L('M30,16 C30,46 48,62 64,68 C80,62 98,46 98,16', 4) + F('M64,62 L88,84 L64,116 L40,84Z') + D('M64,74 L77,86 L64,103 L51,86Z') + F('M64,79 L72,87 L64,97 L56,87Z') + F('M58,58 H70 V68 H58Z'),
 'back': F('M46,18 C54,28 74,28 82,18 L92,28 C96,60 102,88 108,110 L92,104 L80,116 L64,106 L48,116 L36,104 L20,110 C26,88 32,60 36,28Z') + C('M50,34 C48,62 44,86 40,100 M64,32 V102 M78,34 C80,62 84,86 88,100') + F('M54,18 A10,8 0 1 0 74,18 A10,8 0 1 0 54,18Z'),
 'cuirass': F('M42,18 C50,30 78,30 86,18 L108,28 L104,52 L94,56 L92,82 L98,108 C78,116 50,116 30,108 L36,82 L34,56 L24,52 L20,28Z') + C('M64,30 V84 M36,58 C46,72 58,72 64,64 C70,72 82,72 92,58 M36,84 C54,92 74,92 92,84 M34,96 C54,104 74,104 94,96'),
 'gauntlets': F('M42,112 L38,78 L88,78 L84,112Z') + F('M38,76 L36,46 L42,44 L44,22 L53,20 L56,42 L58,16 L68,16 L69,42 L74,20 L83,23 L80,46 L82,56 L92,44 L101,50 L88,76Z') + C('M40,90 H86 M41,101 H85 M44,44 L55,46 M57,44 H69 M70,45 L80,48 M42,60 H78'),
 'greaves': F('M32,14 H96 L98,34 L90,114 H68 L64,52 L60,114 H38 L30,34Z') + C('M32,26 H96 M64,28 V50') + F('M36,62 C42,56 54,56 60,62 L58,78 C52,84 44,84 38,78Z M92,62 C86,56 74,56 68,62 L70,78 C76,84 84,84 90,78Z') + C('M40,96 H59 M69,96 H88'),
 'boots': F('M40,14 H78 L76,66 C92,76 108,82 112,98 V110 H38 L42,66Z') + D('M38,106 H112 V113 H38Z') + C('M40,26 H78 M42,40 H77 M42,54 H76 M44,72 C56,76 66,74 76,66 M88,76 L80,94 M100,84 L93,99'),
 'ring': F('M64,46 A34,34 0 1 0 64.1,46Z M64,58 A22,22 0 1 1 63.9,58Z').replace('<path', '<path fill-rule="evenodd"') + F('M50,44 L46,28 L64,12 L82,28 L78,44 L64,52Z') + D('M55,40 L53,30 L64,20 L75,30 L73,40 L64,45Z') + F('M60,37 L59,31 L64,26 L69,31 L68,37 L64,40Z'),
 'quick': F('M54,30 H74 V50 C94,58 102,74 98,92 C94,108 80,116 64,116 C48,116 34,108 30,92 C26,74 34,58 54,50Z') + F('M52,12 H76 V24 H52Z') + F('M50,24 H78 V32 H50Z') + D('M38,82 C50,76 58,88 70,82 C80,78 86,80 91,82 C92,98 80,108 64,108 C48,108 37,98 38,82Z') + C('M46,64 C40,70 38,74 38,78', 3),
 'throwable': '<g transform="rotate(45 64 64)">' + F('M64,4 L76,38 L70,74 H58 L52,38Z') + C('M64,14 V68') + F('M48,72 H80 V80 H48Z') + F('M59,80 H69 V104 H59Z') + C('M59,87 H69 M59,94 H69') + F('M64,103 A8,8 0 1 0 64.1,103Z') + '</g>',
 'main': '<g transform="rotate(45 64 64)">' + F('M64,-8 L72,6 V84 H56 V6Z') + C('M64,6 V78') + F('M36,82 C44,86 84,86 92,82 L94,92 C84,96 44,96 34,92Z') + F('M59,93 H69 V118 H59Z') + C('M59,100 H69 M59,107 H69 M59,114 H69') + F('M64,116 L73,125 L64,134 L55,125Z') + '</g>',
 'off': F('M64,12 C80,22 96,24 106,22 C108,64 98,96 64,118 C30,96 20,64 22,22 C32,24 48,22 64,12Z') + C('M64,24 C77,32 88,34 96,33 C97,64 88,88 64,105 C40,88 31,64 32,33 C40,34 51,32 64,24Z') + C('M64,30 V98 M36,56 H92') + F('M64,44 L76,56 L64,70 L52,56Z'),
 'quiver': '<g transform="rotate(18 64 64)">' + ''.join(L(f'M{x},50 V{y}', 3) + F(f'M{x},{y-10} L{x+7},{y} V{y+16} L{x},{y+10} L{x-7},{y+16} V{y}Z') for x, y in ((50, 14), (64, 6), (78, 14))) + F('M42,44 H86 L80,118 C72,124 56,124 48,118Z') + F('M40,42 H88 V54 H40Z') + C('M45,70 H83 M47,100 H81 M52,72 L76,98 M76,72 L52,98') + '</g>',
}
S = '<style>html,body{margin:0;background:transparent;overflow:hidden}svg{display:block}</style>'
def shot(html, out, w, h):
    f = os.path.join(tempfile.gettempdir(), 'blunder_' + os.path.basename(out) + '.html'); open(f, 'w', encoding='utf8').write(html)
    subprocess.run([EDGE, '--headless=new', '--disable-gpu', '--hide-scrollbars', '--force-device-scale-factor=1', '--default-background-color=00000000', f'--window-size={w},{h}', '--user-data-dir=' + os.path.join(tempfile.gettempdir(), 'avalonclock_edge'), '--screenshot=' + out, 'file:///' + f.replace('\\', '/')], check=True, capture_output=True, timeout=90)
for n, b in A.items(): shot(S + f'<svg xmlns="http://www.w3.org/2000/svg" width="128" height="128" viewBox="-6 -6 140 140">{DEF}<g filter="url(#w)">{b}</g></svg>', os.path.join(H, f'slot_{n}.png'), 128, 128)
u = 'file:///' + H.replace('\\', '/') + '/'
def cell(x, y, s, n, o): return f'<div style="position:absolute;left:{x}px;top:{y}px;width:{s}px;height:{s}px;box-sizing:border-box;border:15px solid transparent;border-image:url({u}ui_slot.png) 30 fill"></div><img src="{u}slot_{n}.png" style="position:absolute;left:{x+s*.12}px;top:{y+s*.12}px;width:{s*.76}px;opacity:{o}">'
shot('<body style="margin:0;background:#14100d">' + ''.join(cell(12 + i % 7 * 142, 12 + i // 7 * 142, 134, n, 1) + cell(12 + i * 74, 304, 64, n, .6) for i, n in enumerate(A)), PREVIEW, 1010, 380)
