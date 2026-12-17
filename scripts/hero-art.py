"""Draws the website's illustrations: site/assets/hero-oyster.svg, an open oyster with a pearl floating
in sunlit water (transparent, over the page's ocean background), and site/assets/seabed.svg, the sand
at the bottom of the page. Plain SVG (gradients, a few blurs), so it stays sharp at any size and small to download.

    python scripts/hero-art.py
"""
from pathlib import Path
import math, random, sys
ASSETS = Path(__file__).resolve().parent.parent / "site" / "assets"
OUT = ASSETS / "hero-oyster.svg"
random.seed(7)
W,H=1600,900
DX=330
def f(x): return f"{x:.1f}".rstrip('0').rstrip('.')
out=[]
A=out.append
A(f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {W} {H}" role="img" aria-label="An open oyster with a pearl, floating in sunlit water">')
A('''<defs>
<linearGradient id="water" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#1a7fb5"/><stop offset=".35" stop-color="#0d5a92"/><stop offset=".75" stop-color="#083c6c"/><stop offset="1" stop-color="#062a50"/></linearGradient>
<radialGradient id="sun" cx=".72" cy="-.05" r=".7"><stop offset="0" stop-color="#bff3ff" stop-opacity=".55"/><stop offset=".5" stop-color="#7fd6f2" stop-opacity=".12"/><stop offset="1" stop-color="#7fd6f2" stop-opacity="0"/></radialGradient>
<linearGradient id="ray" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#e9fbff" stop-opacity=".55"/><stop offset=".7" stop-color="#e9fbff" stop-opacity=".08"/><stop offset="1" stop-color="#e9fbff" stop-opacity="0"/></linearGradient>
<filter id="blur8" x="-20%" y="-20%" width="140%" height="140%"><feGaussianBlur stdDeviation="8"/></filter>
<filter id="blur20" x="-30%" y="-30%" width="160%" height="160%"><feGaussianBlur stdDeviation="20"/></filter>
<filter id="blur3"><feGaussianBlur stdDeviation="3"/></filter>
<linearGradient id="sand" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#5f7f93"/><stop offset=".25" stop-color="#a9a99a"/><stop offset=".7" stop-color="#cfc4a8"/><stop offset="1" stop-color="#b7a988"/></linearGradient>
<radialGradient id="pool" cx=".5" cy=".5" r=".5"><stop offset="0" stop-color="#fff6df" stop-opacity=".85"/><stop offset=".6" stop-color="#fff1d0" stop-opacity=".25"/><stop offset="1" stop-color="#fff1d0" stop-opacity="0"/></radialGradient>
<linearGradient id="shellOut" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#9b6a58"/><stop offset=".5" stop-color="#6d4537"/><stop offset="1" stop-color="#3f2a2a"/></linearGradient>
<linearGradient id="rimLid" x1="0" y1="1" x2="1" y2="0"><stop offset="0" stop-color="#5d3c33"/><stop offset=".6" stop-color="#a5735e"/><stop offset="1" stop-color="#d9a98c"/></linearGradient>
<radialGradient id="nacreLid" gradientUnits="userSpaceOnUse" cx="830" cy="640" r="430"><stop offset="0" stop-color="#4f73ad"/><stop offset=".4" stop-color="#8fb0de"/><stop offset=".8" stop-color="#cfe0f7"/><stop offset="1" stop-color="#e7f0fd"/></radialGradient>
<radialGradient id="nacreBowl" cx=".55" cy=".35" r=".75"><stop offset="0" stop-color="#f4f8ff"/><stop offset=".5" stop-color="#c8d9f2"/><stop offset="1" stop-color="#7f97c4"/></radialGradient>
<linearGradient id="sheen" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#ffd6f0" stop-opacity="0"/><stop offset=".45" stop-color="#ffd6f0" stop-opacity=".35"/><stop offset=".6" stop-color="#c9f2ff" stop-opacity=".35"/><stop offset="1" stop-color="#c9f2ff" stop-opacity="0"/></linearGradient>
<radialGradient id="pearl" cx=".38" cy=".33" r=".75"><stop offset="0" stop-color="#ffffff"/><stop offset=".35" stop-color="#f6f2fb"/><stop offset=".7" stop-color="#d9d6ee"/><stop offset="1" stop-color="#9ea6cf"/></radialGradient>
<radialGradient id="pearlPink" cx=".75" cy=".7" r=".55"><stop offset="0" stop-color="#ffb9de" stop-opacity=".55"/><stop offset="1" stop-color="#ffb9de" stop-opacity="0"/></radialGradient>
<radialGradient id="pearlCyan" cx=".2" cy=".75" r=".5"><stop offset="0" stop-color="#9ff0ff" stop-opacity=".55"/><stop offset="1" stop-color="#9ff0ff" stop-opacity="0"/></radialGradient>
<radialGradient id="pearlGold" cx=".8" cy=".25" r=".4"><stop offset="0" stop-color="#fff0c2" stop-opacity=".6"/><stop offset="1" stop-color="#fff0c2" stop-opacity="0"/></radialGradient>
<radialGradient id="glow" cx=".5" cy=".5" r=".5"><stop offset="0" stop-color="#ffffff" stop-opacity=".55"/><stop offset="1" stop-color="#bfe9ff" stop-opacity="0"/></radialGradient>
<radialGradient id="bub" cx=".35" cy=".3" r=".7"><stop offset="0" stop-color="#ffffff" stop-opacity=".55"/><stop offset=".55" stop-color="#bdefff" stop-opacity=".08"/><stop offset="1" stop-color="#bdefff" stop-opacity=".35"/></radialGradient>
<linearGradient id="haze" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#0b4a7c" stop-opacity=".9"/><stop offset=".45" stop-color="#3d7499" stop-opacity=".45"/><stop offset="1" stop-color="#9fb3b8" stop-opacity="0"/></linearGradient>
<radialGradient id="halo" cx=".5" cy=".5" r=".5"><stop offset="0" stop-color="#9fe3ff" stop-opacity=".32"/><stop offset=".6" stop-color="#5fb7e6" stop-opacity=".1"/><stop offset="1" stop-color="#5fb7e6" stop-opacity="0"/></radialGradient>
</defs>''')
A(f'<rect width="{W}" height="{H}" fill="url(#sun)"/>')
# surface ripples
for i in range(14):
    y=18+i*9+random.uniform(-3,3); x0=random.uniform(-100,900); w=random.uniform(300,900)
    A(f'<path d="M{f(x0)} {f(y)} q{f(w/4)} -6 {f(w/2)} 0 t{f(w/2)} 0" fill="none" stroke="#d8f6ff" stroke-opacity="{f(.25-i*.015)}" stroke-width="{f(3-i*.15)}"/>')
# rays from top right
rays=[]
for i in range(9):
    sx=1260+i*50+random.uniform(-20,20); ang=math.radians(108+i*1.0+random.uniform(-2,2)); L=1100
    w0=random.uniform(14,40); w1=w0*random.uniform(4,7)
    ex=sx+math.cos(ang)*L; ey=-40+math.sin(ang)*L
    nx,ny=-math.sin(ang),math.cos(ang)
    pts=[(sx+nx*w0/2,-40+ny*w0/2),(sx-nx*w0/2,-40-ny*w0/2),(ex-nx*w1/2,ey-ny*w1/2),(ex+nx*w1/2,ey+ny*w1/2)]
    A(f'<polygon points="{" ".join(f(a)+","+f(b) for a,b in pts)}" fill="url(#ray)" opacity="{f(random.uniform(.55,.95))}" filter="url(#blur8)"/>')
# shadow under shell
A(f'<g transform="translate({DX} 0)">')
A('<ellipse cx="830" cy="520" rx="470" ry="360" fill="url(#halo)"/>')
# lid: a rounded scallop shell hinged at the back of the bowl, tilted up and back
LC=(828,642); LRX,LRY,TILT=312,410,0
def lid_pts(scale=1.0, bumps=11, amp=14, extra=0):
    pts=[]; n=220; tl=math.radians(TILT)
    for k in range(n+1):
        a=math.pi+math.pi*k/n
        b=amp*abs(math.sin(math.pi*bumps*k/n))*scale
        x=math.cos(a)*(LRX*scale+extra+b); y=math.sin(a)*(LRY*scale+extra+b)
        # flatten near the hinge so it reads as a shell, not an ellipse
        y*=1-0.18*(1-abs(math.cos(a)))**3*0
        xr=x*math.cos(tl)-y*math.sin(tl); yr=x*math.sin(tl)+y*math.cos(tl)
        pts.append((LC[0]+xr, LC[1]+yr*0.98))
    return pts
def poly(pts): return 'M'+' L'.join(f(x)+' '+f(y) for x,y in pts)+'Z'
A(f'<path d="{poly(lid_pts(1,extra=22,amp=18))}" fill="url(#rimLid)"/>')
A(f'<path d="{poly(lid_pts(1))}" fill="url(#nacreLid)"/>')
for sc,op in ((0.86,.22),(0.7,.2),(0.53,.18),(0.36,.16)):
    pts=lid_pts(sc,amp=10)
    A('<path d="M'+' L'.join(f(x)+' '+f(y) for x,y in pts)+'" fill="none" stroke="#ffffff" stroke-opacity="'+f(op)+'" stroke-width="4"/>')
# soft ribs, curving from the hinge to each scallop
tl=math.radians(TILT)
for k in range(1,11):
    a=math.pi+math.pi*k/11
    x=math.cos(a)*LRX*.97; y=math.sin(a)*LRY*.97
    ex=LC[0]+x*math.cos(tl)-y*math.sin(tl); ey=LC[1]+x*math.sin(tl)+y*math.cos(tl)
    mx=(LC[0]+ex)/2+(ex-LC[0])*.08; my=(LC[1]+ey)/2
    A(f'<path d="M{f(LC[0])} {f(LC[1]-20)} Q{f(mx)} {f(my)} {f(ex)} {f(ey)}" fill="none" stroke="#6d8cc4" stroke-opacity=".22" stroke-width="7" stroke-linecap="round"/>')
A(f'<path d="{poly(lid_pts(1))}" fill="url(#sheen)"/>')
# bowl
A('<clipPath id="bowlClip"><path d="M500 640 C 520 735 650 770 830 770 C 1010 770 1130 735 1150 640 Z"/></clipPath><path d="M500 640 C 520 735 650 770 830 770 C 1010 770 1130 735 1150 640 Z" fill="url(#shellOut)"/><g clip-path="url(#bowlClip)">')
# bowl flutes
for k in range(10):
    x=520+k*66
    A(f'<path d="M{x} 640 C {x+12} 690 {x+22} 730 {x+(k-4.5)*10} 790" fill="none" stroke="#2f1d1d" stroke-opacity=".35" stroke-width="5"/>')
A('</g>')
# scalloped rim of bowl (ellipse)
cx,cy,rx,ry=825,638,330,62
pts=[]
for k in range(121):
    t=2*math.pi*k/120
    bump=8*abs(math.sin(t*9))
    pts.append((cx+math.cos(t)*(rx+bump), cy+math.sin(t)*(ry+bump*.4)))
A('<path d="M'+' L'.join(f(x)+' '+f(y) for x,y in pts)+'Z" fill="#b5826b"/>')
A(f'<ellipse cx="{cx}" cy="{cy+2}" rx="{rx-18}" ry="{ry-14}" fill="url(#nacreBowl)"/>')
A(f'<ellipse cx="{cx}" cy="{cy+2}" rx="{rx-18}" ry="{ry-14}" fill="url(#sheen)"/>')
# pearl
px,py,pr=872,590,84
A(f'<circle cx="{px}" cy="{py}" r="{pr*2.3}" fill="url(#glow)"/>')
A(f'<ellipse cx="{px+6}" cy="{py+pr-8}" rx="{pr*.9}" ry="16" fill="#3c4f7a" opacity=".35" filter="url(#blur3)"/>')
A(f'<circle cx="{px}" cy="{py}" r="{pr}" fill="url(#pearl)"/><circle cx="{px}" cy="{py}" r="{pr}" fill="url(#pearlPink)"/><circle cx="{px}" cy="{py}" r="{pr}" fill="url(#pearlCyan)"/><circle cx="{px}" cy="{py}" r="{pr}" fill="url(#pearlGold)"/>')
A(f'<ellipse cx="{px-24}" cy="{py-28}" rx="22" ry="13" transform="rotate(-35 {px-24} {py-28})" fill="#ffffff" opacity=".95"/>')
A(f'<circle cx="{px+30}" cy="{py+34}" r="5" fill="#ffffff" opacity=".6"/>')
# bubbles
bubbles=[(470,560,24),(445,480,15),(480,415,10),(455,360,7),(485,315,5),(1240,560,9),(1270,500,6),(1210,470,4),(700,360,5),(980,210,7),(1010,170,4)]
for x,y,r in bubbles:
    A(f'<circle cx="{x}" cy="{y}" r="{r}" fill="url(#bub)" stroke="#e6fbff" stroke-opacity=".7" stroke-width="{f(max(1.2,r/10))}"/><ellipse cx="{f(x-r*.35)}" cy="{f(y-r*.4)}" rx="{f(r*.28)}" ry="{f(r*.16)}" transform="rotate(-35 {f(x-r*.35)} {f(y-r*.4)})" fill="#fff" opacity=".9"/>')
A('</g>')
# particles
for i in range(60):
    x=random.uniform(0,W); y=random.uniform(60,640); r=random.uniform(.8,2.4)
    A(f'<circle cx="{f(x)}" cy="{f(y)}" r="{f(r)}" fill="#dff7ff" opacity="{f(random.uniform(.2,.6))}"/>')
A('</svg>')
open(OUT, "w").write('\n'.join(out))

# ---- The seabed at the bottom of the page: a reef in deep water. Light rays reach down onto rippled sand
# with soft caustics; kelp sways on rocks at both sides, with fan corals, a scallop, a starfish and a small
# oyster. Everything is hazed toward the water's blue so it sits in the dark-water page, and the front fades
# into the page's deepest blue so the footer text reads in white.
SW, SH = 1600, 440
random.seed(23)
out = []
A = out.append
def P(pts): return 'M' + ' L'.join(f(x) + ' ' + f(y) for x, y in pts)
def smooth(pts):
    # Catmull-Rom through the points, as cubic Beziers
    d = f'M{f(pts[0][0])} {f(pts[0][1])}'
    for i in range(len(pts) - 1):
        p0 = pts[max(i - 1, 0)]; p1 = pts[i]; p2 = pts[i + 1]; p3 = pts[min(i + 2, len(pts) - 1)]
        c1 = (p1[0] + (p2[0] - p0[0]) / 6, p1[1] + (p2[1] - p0[1]) / 6)
        c2 = (p2[0] - (p3[0] - p1[0]) / 6, p2[1] - (p3[1] - p1[1]) / 6)
        d += f' C{f(c1[0])} {f(c1[1])} {f(c2[0])} {f(c2[1])} {f(p2[0])} {f(p2[1])}'
    return d
def ridge(y0, amp, n, x0=-40, x1=SW + 40, seed=0):
    r = random.Random(seed)
    return [(x0 + (x1 - x0) * i / n, y0 + r.uniform(-amp, amp)) for i in range(n + 1)]
A(f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {SW} {SH}" preserveAspectRatio="xMidYMax slice" aria-hidden="true">')
A("""<style>
.sway{transform-box:fill-box;transform-origin:50% 100%;animation:sway 11s ease-in-out infinite alternate}
.s2{animation-duration:13s;animation-delay:-4s}.s3{animation-duration:9s;animation-delay:-7s}
@keyframes sway{from{transform:rotate(-2deg)}to{transform:rotate(2deg)}}
@media (prefers-reduced-motion:reduce){.sway{animation:none}}
</style>
<defs>
<linearGradient id="sbRay" x1="0" y1="0" x2="0" y2="1"><stop offset=".05" stop-color="#cdefff" stop-opacity="0"/><stop offset=".45" stop-color="#cdefff" stop-opacity=".11"/><stop offset=".8" stop-color="#cdefff" stop-opacity=".04"/><stop offset="1" stop-color="#cdefff" stop-opacity="0"/></linearGradient>
<linearGradient id="sbFar" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#0f4572"/><stop offset="1" stop-color="#082d52"/></linearGradient>
<linearGradient id="sbRock" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#1d5a7c"/><stop offset=".45" stop-color="#11405f"/><stop offset="1" stop-color="#0a2b47"/></linearGradient>
<linearGradient id="sbSand" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#7d9696"/><stop offset=".18" stop-color="#5f7d84"/><stop offset=".5" stop-color="#365670"/><stop offset="1" stop-color="#1b3a55"/></linearGradient>
<linearGradient id="sbFade" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#031a33" stop-opacity="0"/><stop offset=".4" stop-color="#031a33" stop-opacity=".3"/><stop offset="1" stop-color="#031a33" stop-opacity=".9"/></linearGradient>
<linearGradient id="sbKelp" x1="0" y1="1" x2="0" y2="0"><stop offset="0" stop-color="#0f4b4c"/><stop offset=".6" stop-color="#1f7f6e"/><stop offset="1" stop-color="#4fbf95"/></linearGradient>
<linearGradient id="sbKelpBack" x1="0" y1="1" x2="0" y2="0"><stop offset="0" stop-color="#0b3746"/><stop offset="1" stop-color="#1b5f63"/></linearGradient>
<linearGradient id="sbCoral" x1="0" y1="1" x2="0" y2="0"><stop offset="0" stop-color="#8c4a5e"/><stop offset="1" stop-color="#e48a86"/></linearGradient>
<linearGradient id="sbCoral2" x1="0" y1="1" x2="0" y2="0"><stop offset="0" stop-color="#7a5466"/><stop offset="1" stop-color="#f0a879"/></linearGradient>
<linearGradient id="sbShell" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#e9d6c6"/><stop offset="1" stop-color="#9a7f7a"/></linearGradient>
<linearGradient id="sbOyster" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#b48a76"/><stop offset="1" stop-color="#5e4540"/></linearGradient>
<radialGradient id="sbPool" cx=".5" cy=".5" r=".5"><stop offset="0" stop-color="#d9f4ff" stop-opacity=".22"/><stop offset="1" stop-color="#d9f4ff" stop-opacity="0"/></radialGradient>
<linearGradient id="sbLid" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#c79a82"/><stop offset="1" stop-color="#6e4b42"/></linearGradient>
<radialGradient id="sbNacre" cx=".5" cy=".5" r=".6"><stop offset="0" stop-color="#e8eefb"/><stop offset="1" stop-color="#8ea3c9"/></radialGradient>
<radialGradient id="sbPearl" cx=".38" cy=".35" r=".7"><stop offset="0" stop-color="#ffffff"/><stop offset=".6" stop-color="#dfe8f6"/><stop offset="1" stop-color="#9fb3d4"/></radialGradient>
<filter id="sbBlur2"><feGaussianBlur stdDeviation="2"/></filter>
<filter id="sbBlur10" x="-20%" y="-20%" width="140%" height="140%"><feGaussianBlur stdDeviation="10"/></filter>
<filter id="sbCaustic" x="0" y="0" width="100%" height="100%">
  <feTurbulence type="fractalNoise" baseFrequency=".011 .034" numOctaves="2" seed="4"/>
  <feColorMatrix type="matrix" values="0 0 0 0 .86  0 0 0 0 .96  0 0 0 0 1  1 0 0 0 0"/>
  <feComponentTransfer><feFuncA type="table" tableValues="0 0 0 .15 .9 .15 0 0 0"/></feComponentTransfer>
  <feGaussianBlur stdDeviation=".6"/>
</filter>
<linearGradient id="sbCausticFade" x1="0" y1="0" x2="0" y2="1"><stop offset=".5" stop-color="#fff" stop-opacity=".55"/><stop offset=".72" stop-color="#fff" stop-opacity=".22"/><stop offset=".92" stop-color="#fff" stop-opacity="0"/></linearGradient>
<mask id="sbCausticMask"><rect width="1600" height="440" fill="url(#sbCausticFade)"/></mask>
</defs>""")
# light rays slanting down from the surface
for x, w, sk in ((280, 120, 150), (560, 70, 120), (760, 160, 110), (1040, 90, 80), (1260, 130, 60)):
    A(f'<path d="{P([(x + w * .3, -20), (x + w * .7, -20), (x + w + sk, 330), (x + sk - w * .3, 330)])}Z" fill="url(#sbRay)" filter="url(#sbBlur10)"/>')
# distant dunes, hazed into the water, with a few coral heads
A(f'<path d="{smooth(ridge(205, 16, 9, seed=3))} L{SW + 40} {SH} L-40 {SH}Z" fill="url(#sbFar)" opacity=".75"/>')
for x, h in ((470, 34), (640, 22), (930, 28), (1110, 40)):
    for k in range(5):
        a = -math.pi / 2 + (k - 2) * .34
        A(f'<path d="M{x} 206 q{f(math.cos(a) * h * .3)} {f(-h * .4)} {f(math.cos(a) * h * .55)} {f(math.sin(a) * h)}" fill="none" stroke="#12496f" stroke-width="6" stroke-linecap="round" opacity=".7"/>')
def kelp(x, base, h, sway, cls, grad, width=7, seed=0):
    r = random.Random(seed); n = 7
    ts = [i / n for i in range(n + 1)]
    pts = [(x + math.sin(t * 2.4 + seed) * sway * t, base - h * t) for t in ts]
    g = [f'<g class="sway {cls}">']
    left = [(px - width * (1 - t * .7) / 2, py) for (px, py), t in zip(pts, ts)]
    right = [(px + width * (1 - t * .7) / 2, py) for (px, py), t in zip(pts, ts)][::-1]
    g.append(f'<path d="{smooth(left)} L{f(right[0][0])} {f(right[0][1])} C{smooth(right).split(" C", 1)[1]}Z" fill="url(#{grad})"/>')
    for i in range(1, n + 1):
        t = i / n; px, py = pts[i]; side = 1 if i % 2 else -1
        L = r.uniform(26, 40) * (1 - t * .35); lift = r.uniform(14, 24)
        g.append(f'<path d="M{f(px)} {f(py)} Q{f(px + side * L * .45)} {f(py - lift * 1.25 - 6)} {f(px + side * L)} {f(py - lift)} Q{f(px + side * L * .55)} {f(py - lift * .2 + 4)} {f(px)} {f(py + 4)}Z" fill="url(#{grad})" opacity=".92"/>')
    g.append('</g>'); A(''.join(g))
# back kelp, behind the rocks
for x, h, s, sd in ((60, 210, 26, 1), (150, 180, -22, 2), (1450, 205, -24, 3), (1555, 175, 20, 4)):
    kelp(x, 236, h, s, 's2', 'sbKelpBack', width=6, seed=sd)
# rocks at both sides, with a soft rim of light on top
def rock(pts):
    A(f'<path d="{smooth(pts)} L{f(pts[-1][0])} {SH} L{f(pts[0][0])} {SH}Z" fill="url(#sbRock)"/>')
    A(f'<path d="{smooth(pts)}" fill="none" stroke="#6fc3e0" stroke-opacity=".28" stroke-width="2.5" filter="url(#sbBlur2)"/>')
rock([(-40, 200), (40, 172), (130, 160), (230, 176), (300, 206), (360, 246), (400, 280)])
rock([(1190, 282), (1250, 236), (1330, 190), (1420, 168), (1520, 176), (1640, 196)])
# corals on the rocks: soft branching sea fans with round tips, and a few tube sponges
def fan(cx, cy, R, grad, tip, seed):
    r = random.Random(seed); g = ['<g class="sway s3">']; tips = []
    def branch(x, y, a, L, wdt, depth):
        x2 = x + math.cos(a) * L; y2 = y + math.sin(a) * L
        g.append(f'<path d="M{f(x)} {f(y)} Q{f((x + x2) / 2 + r.uniform(-5, 5))} {f((y + y2) / 2)} {f(x2)} {f(y2)}" fill="none" stroke="url(#{grad})" stroke-width="{f(wdt)}" stroke-linecap="round"/>')
        if depth:
            for da in (-.38, .38):
                branch(x2, y2, a + da + r.uniform(-.1, .1), L * r.uniform(.72, .84), wdt * .74, depth - 1)
        else:
            tips.append((x2, y2, wdt))
    for k in range(3):
        branch(cx, cy, -math.pi / 2 + (k - 1) * .42, R * .36, 9, 3)
    for x, y, w in tips:
        g.append(f'<circle cx="{f(x)}" cy="{f(y)}" r="{f(w * .9)}" fill="{tip}"/>')
    g.append('</g>'); A(''.join(g))
def tubes(x, y, hs, col, rim):
    g = []
    for i, h in enumerate(hs):
        tx = x + i * 15; w = 12
        g.append(f'<path d="M{tx} {y} L{tx + 1} {y - h} Q{tx + w / 2} {y - h - 3} {tx + w - 1} {y - h} L{tx + w} {y}Z" fill="{col}"/>'
                 f'<ellipse cx="{f(tx + w / 2)}" cy="{f(y - h)}" rx="{f(w / 2 - 1)}" ry="2.6" fill="{rim}"/>')
    A(''.join(g))
fan(250, 180, 150, 'sbCoral', '#f2a19a', 5)
fan(1360, 188, 130, 'sbCoral2', '#f7bf93', 6)
tubes(318, 232, (30, 44, 24), '#6b5a8c', '#2f2448')
tubes(1238, 248, (26, 38), '#3f7f8c', '#163848')
# front kelp
for x, h, s, sd in ((22, 270, 30, 11), (104, 240, -26, 12), (196, 200, 22, 13), (1400, 190, -20, 14), (1490, 265, 28, 15), (1580, 235, -24, 16)):
    kelp(x, 300, h, s, 's3' if sd % 2 else '', 'sbKelp', width=8, seed=sd)
# the sand floor, with caustic light and ripples
sand = [(-40, 268), (200, 262), (420, 250), (640, 244), (800, 242), (980, 245), (1200, 252), (1420, 262), (1640, 270)]
floor = f'{smooth(sand)} L1640 {SH} L-40 {SH}Z'
A(f'<clipPath id="sbFloorClip"><path d="{floor}"/></clipPath>')
A(f'<path d="{floor}" fill="url(#sbSand)"/>')
A('<ellipse cx="820" cy="282" rx="520" ry="46" fill="url(#sbPool)"/>')
A('<g clip-path="url(#sbFloorClip)" mask="url(#sbCausticMask)"><rect width="1600" height="440" filter="url(#sbCaustic)"/></g>')
for i in range(22):
    t = i / 22; y = 268 + t * t * 150 + random.uniform(-4, 4)
    x = random.uniform(-100, SW); w = random.uniform(180, 420) * (.7 + t)
    a = .16 * (1 - t * .6)
    A(f'<path d="M{f(x)} {f(y)} q{f(w / 2)} {f(-6 - t * 6)} {f(w)} 0" fill="none" stroke="#c9e2e6" stroke-opacity="{f(a)}" stroke-width="{f(1.2 + t * 1.6)}" stroke-linecap="round"/>'
      f'<path d="M{f(x + 6)} {f(y + 3 + t * 3)} q{f(w / 2)} {f(-6 - t * 6)} {f(w - 12)} 0" fill="none" stroke="#0f2b44" stroke-opacity="{f(a * 1.4)}" stroke-width="{f(1.2 + t * 1.6)}" stroke-linecap="round"/>')
# a scallop shell
g = ['<g transform="translate(1130 318)">', '<ellipse cx="2" cy="6" rx="30" ry="7" fill="#06192d" opacity=".45" filter="url(#sbBlur2)"/>',
     '<path d="M0 4 C-30 2 -32 -22 -16 -30 C-6 -36 6 -36 16 -30 C32 -22 30 2 0 4Z" fill="url(#sbShell)"/>']
for k in range(-3, 4):
    g.append(f'<path d="M0 3 L{f(k * 8.5)} -31" stroke="#8d7069" stroke-opacity=".55" stroke-width="1.6"/>')
g.append('<path d="M-9 3 L-13 9 L13 9 L9 3Z" fill="#b99c90"/></g>'); A(''.join(g))
# a starfish
cx, cy, R = 1262, 352, 26
pts = []
for k in range(10):
    a = math.radians(12 + k * 36 - 90); rr = R if k % 2 == 0 else R * .42
    pts.append((cx + math.cos(a) * rr, cy + math.sin(a) * rr * .62))
A(f'<ellipse cx="{cx + 3}" cy="{cy + 6}" rx="{R}" ry="{f(R * .35)}" fill="#06192d" opacity=".4" filter="url(#sbBlur2)"/>')
A('<path d="M' + ' '.join(f'{f(x)} {f(y)}' for x, y in pts) + 'Z" fill="#d9775a" stroke="#d9775a" stroke-width="7" stroke-linejoin="round"/>')
for x, y in pts[::2]:
    A(f'<path d="M{cx} {cy} L{f(x)} {f(y)}" stroke="#f3b08c" stroke-opacity=".55" stroke-width="2" stroke-linecap="round"/>')
# a small oyster resting on the sand, a nod to the one at the top of the page: its lid lifted, the pearl inside
g = ['<g transform="translate(410 288) scale(.9)">',
     '<ellipse cx="2" cy="14" rx="58" ry="10" fill="#06192d" opacity=".55" filter="url(#sbBlur2)"/>',
     # the bowl and its pearly inside
     '<path d="M-50 2 C-48 16 -22 22 2 22 C26 22 50 16 52 2 Z" fill="#5b4140"/>',
     '<ellipse cx="1" cy="3" rx="46" ry="9" fill="url(#sbNacre)"/>',
     '<circle cx="6" cy="-2" r="9" fill="url(#sbPearl)"/><circle cx="3" cy="-5" r="2.6" fill="#fff" opacity=".95"/>']
# the lid: a fan of ribs lifted above the bowl, rim catching the light
lid = []
for k in range(15):
    a = math.radians(196 + k * (148 / 14)); rr = 50 + (3 if k % 2 else 0)
    lid.append((2 + math.cos(a) * rr, -4 + math.sin(a) * rr * .72))
g.append('<path d="M-46 -2 ' + ' '.join(f'L{f(x)} {f(y)}' for x, y in lid) + ' L48 -2 Q2 -10 -46 -2Z" fill="url(#sbLid)" stroke="#d8b39b" stroke-opacity=".6" stroke-width="1.4" stroke-linejoin="round"/>')
for x, y in lid[1:-1:2]:
    g.append(f'<path d="M2 -6 L{f(x * .92 + .16)} {f(y * .92 - .3)}" stroke="#f1dccb" stroke-opacity=".28" stroke-width="1.3"/>')
g.append('</g>'); A(''.join(g))
# pebbles
for i in range(14):
    t = random.random(); y = 290 + t * 120; x = random.uniform(120, SW - 120); r = 2.5 + t * 6
    A(f'<ellipse cx="{f(x + 2)}" cy="{f(y + r * .5)}" rx="{f(r * 1.7)}" ry="{f(r * .5)}" fill="#06192d" opacity=".35"/>'
      f'<ellipse cx="{f(x)}" cy="{f(y)}" rx="{f(r * 1.5)}" ry="{f(r)}" fill="#5d7684"/><ellipse cx="{f(x - r * .4)}" cy="{f(y - r * .35)}" rx="{f(r * .6)}" ry="{f(r * .3)}" fill="#c9dde3" opacity=".45"/>')
# marine snow drifting in the water above
for i in range(46):
    x = random.uniform(0, SW); y = random.uniform(10, 250); r = random.uniform(.7, 1.9)
    A(f'<circle cx="{f(x)}" cy="{f(y)}" r="{f(r)}" fill="#dff4ff" opacity="{f(random.uniform(.15, .45))}"/>')
# fade the front into the page's deepest blue, where the footer text sits
A(f'<rect y="230" width="{SW}" height="{SH - 230}" fill="url(#sbFade)"/>')
A('</svg>')
(ASSETS / "seabed.svg").write_text("\n".join(out))
