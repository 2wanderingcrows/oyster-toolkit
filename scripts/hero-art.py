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

# ---- The seabed at the bottom of the page: sand, ripples, pebbles and a little seaweed.
SW, SH = 1600, 360
out = []
A = out.append
A(f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {SW} {SH}" preserveAspectRatio="xMidYMax slice" aria-hidden="true">')
A('''<defs>
<linearGradient id="sand" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#4f6f80"/><stop offset=".22" stop-color="#9c9a88"/><stop offset=".6" stop-color="#cfc4a6"/><stop offset="1" stop-color="#d9ceb1"/></linearGradient>
<linearGradient id="weed" x1="0" y1="1" x2="0" y2="0"><stop offset="0" stop-color="#1f6b5a"/><stop offset="1" stop-color="#3fa58a" stop-opacity=".85"/></linearGradient>
<radialGradient id="pool" cx=".5" cy=".5" r=".5"><stop offset="0" stop-color="#fff6df" stop-opacity=".55"/><stop offset="1" stop-color="#fff1d0" stop-opacity="0"/></radialGradient>
</defs>''')
random.seed(11)
# seaweed behind the sand line
for x0, n, hgt in ((90, 4, 200), (230, 3, 150), (1380, 4, 210), (1500, 3, 140)):
    for i in range(n):
        x = x0 + i * 22; h = hgt * random.uniform(.7, 1.05); sway = random.uniform(-40, 40)
        A(f'<path d="M{f(x)} 150 C {f(x + sway)} {f(150 - h * .35)} {f(x - sway)} {f(150 - h * .7)} {f(x + sway * .6)} {f(150 - h)}" fill="none" stroke="url(#weed)" stroke-width="{f(random.uniform(9, 14))}" stroke-linecap="round"/>')
A('<path d="M0 120 C 260 92 520 104 800 112 C 1080 120 1340 96 1600 118 V360 H0Z" fill="url(#sand)"/>')
A('<ellipse cx="800" cy="250" rx="700" ry="110" fill="url(#pool)"/>')
for i in range(30):
    x = random.uniform(0, SW); y = random.uniform(150, 340); w = random.uniform(60, 200)
    A(f'<path d="M{f(x)} {f(y)} q{f(w / 2)} -7 {f(w)} 0" fill="none" stroke="#8d8068" stroke-opacity=".3" stroke-width="2"/>')
for i in range(16):
    x = random.uniform(0, SW); y = random.uniform(160, 340); r = random.uniform(3, 9)
    A(f'<ellipse cx="{f(x)}" cy="{f(y)}" rx="{f(r * 1.6)}" ry="{f(r)}" fill="#8a8574" fill-opacity=".5"/><ellipse cx="{f(x - r * .4)}" cy="{f(y - r * .35)}" rx="{f(r * .7)}" ry="{f(r * .35)}" fill="#f4eedc" fill-opacity=".4"/>')
# two rocks
for cx, cy, rx, ry in ((330, 150, 70, 34), (1250, 146, 90, 40)):
    A(f'<ellipse cx="{cx}" cy="{cy}" rx="{rx}" ry="{ry}" fill="#4d5d68"/><ellipse cx="{cx - rx * .25}" cy="{cy - ry * .35}" rx="{rx * .55}" ry="{ry * .4}" fill="#6f8290" opacity=".7"/>')
A('</svg>')
(ASSETS / "seabed.svg").write_text("\n".join(out))
