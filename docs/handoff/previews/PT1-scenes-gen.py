import random, math, json, sys
random.seed(7)
def corners(w,h): return f"M0,0 L0.01,0 L0.01,0.01 Z M{w-0.01},{h-0.01} L{w},{h-0.01} L{w},{h} Z "
def ell(cx,cy,rx,ry): return f"M{cx-rx:.1f},{cy:.1f} A{rx:.1f},{ry:.1f} 0 1 0 {cx+rx:.1f},{cy:.1f} A{rx:.1f},{ry:.1f} 0 1 0 {cx-rx:.1f},{cy:.1f} Z "
def cloud(x,y,s):
    return ell(x,y,40*s,14*s)+ell(x-18*s,y-8*s,20*s,14*s)+ell(x+14*s,y-12*s,24*s,18*s)
def ridge(points,w,h):  # smooth hills through points, closed to bottom
    d=f"M0,{h} L{points[0][0]},{points[0][1]} "
    for i in range(1,len(points)):
        x0,y0=points[i-1];x1,y1=points[i];mx=(x0+x1)/2
        d+=f"C{mx},{y0} {mx},{y1} {x1},{y1} "
    d+=f"L{w},{h} Z "
    return d
def peaks(points,w,h):
    d=f"M0,{h} "+" ".join(f"L{x},{y}" for x,y in points)+f" L{w},{h} Z "
    return d
def waves(y,amp,period,thick,w=1000):
    d=f"M0,{y} "
    x=0
    while x<w:
        d+=f"Q{x+period/4},{y-amp} {x+period/2},{y} T{x+period},{y} "
        x+=period
    d+=f"L{w},{y+thick} "
    x=w
    while x>0:
        d+=f"Q{x-period/4},{y+thick+amp} {x-period/2},{y+thick} T{x-period},{y+thick} "
        x-=period
    return d+"Z "
def pine(x,base,hgt,wd):
    t=base-hgt
    return (f"M{x},{t} L{x+wd*0.35},{t+hgt*0.35} L{x+wd*0.2},{t+hgt*0.35} L{x+wd*0.5},{t+hgt*0.7} L{x+wd*0.3},{t+hgt*0.7} "
            f"L{x+wd*0.6},{base-6} L{x+wd*0.08},{base-6} L{x+wd*0.08},{base} L{x-wd*0.08},{base} L{x-wd*0.08},{base-6} L{x-wd*0.6},{base-6} "
            f"L{x-wd*0.3},{t+hgt*0.7} L{x-wd*0.5},{t+hgt*0.7} L{x-wd*0.2},{t+hgt*0.35} L{x-wd*0.35},{t+hgt*0.35} Z ")
def flake(x,y,r): return ell(x,y,r,r)
def rect(x,y,w,h): return f"M{x},{y} L{x+w},{y} L{x+w},{y+h} L{x},{y+h} Z "
def tower(x,top,w,base,windows=True,spire=False):
    d=rect(x,top,w,base-top)
    if spire: d+=f"M{x+w/2-1.5},{top-28} L{x+w/2+1.5},{top-28} L{x+w/2+1.5},{top} L{x+w/2-1.5},{top} Z "
    if windows:
        cols=max(2,int(w//9)); gx=w/cols
        yy=top+8
        while yy<base-10:
            for c in range(cols):
                if random.random()<0.75: d+=rect(round(x+c*gx+gx*0.3,1),yy,round(gx*0.4,1),4)
            yy+=10
    return d
sun=lambda: corners(100,100)+ell(50,50,40,40)
S={}
# 1 Water: clouds, sun, far hills, near ripples
S["Water"]=dict(
 sky=corners(1000,600)+cloud(160,90,1.2)+cloud(430,60,0.8)+cloud(820,120,1.0),
 sun=sun(),
 far=corners(1000,200)+ridge([(0,120),(140,95),(300,118),(470,88),(640,112),(820,92),(1000,115)],1000,200),
 near=corners(1000,200)+waves(140,6,120,10)+waves(165,5,90,8)+waves(186,4,70,14),
 side=corners(262,120)+waves(70,4,52,6,262)+waves(88,3,40,6,262)+waves(104,3,30,16,262))
# 2 Waterfall: mist clouds, cliffs with a gap (far), falling water + pool (near)
cl=peaks([(0,40),(60,30),(120,45),(200,20),(290,38),(380,25),(430,30),(432,200),(568,200),(570,28),(640,18),(720,40),(800,22),(900,36),(1000,26)],1000,200)
falls="M432,24 L568,24 L576,176 L424,176 Z "+"".join(f"M{445+i*15},{40+(i*13)%30} L{447+i*15},{40+(i*13)%30} L{449+i*15},{150} L{447+i*15},{150} Z " for i in range(8))
S["Waterfall"]=dict(
 sky=corners(1000,600)+cloud(500,40,1.4)+cloud(250,110,0.9)+cloud(760,90,1.0),
 sun=sun(),
 far=corners(1000,200)+cl,
 near=corners(1000,200)+falls+waves(168,5,80,32)+"".join(ell(420+i*30,172,14,6) for i in range(6)),
 side=corners(262,120)+peaks([(0,70),(60,58),(108,66),(110,120),(152,120),(154,62),(200,55),(262,68)],262,120)+"M110,66 L152,66 L156,104 L106,104 Z "+waves(100,3,40,20,262))
# 3 Earth: desert mesas (far), dunes (near), sun, a few birds
birds="".join(f"M{x},{y} Q{x+7},{y-6} {x+14},{y} Q{x+21},{y-6} {x+28},{y} Q{x+21},{y-3} {x+14},{y+2} Q{x+7},{y-3} {x},{y} Z " for x,y in [(820,250),(860,230),(900,262),(120,300),(160,282)])
S["Earth"]=dict(
 sky=corners(1000,600)+birds,
 sun=sun(),
 far=corners(1000,200)+peaks([(0,140),(60,140),(80,70),(200,70),(220,140),(380,140),(400,95),(470,95),(490,140),(700,140),(720,55),(860,55),(880,140),(1000,140)],1000,200),
 near=corners(1000,200)+ridge([(0,165),(180,150),(360,172),(540,148),(760,170),(1000,152)],1000,200),
 side=corners(262,120)+peaks([(0,90),(40,90),(55,45),(130,45),(145,90),(262,90)],262,120)+ridge([(0,105),(130,96),(262,108)],262,120))
# 4 Winter: snowflakes, pale sun, snowy mountains, pines
fl="".join(flake(random.uniform(0,1000),random.uniform(0,560),random.choice([2,2.5,3,4])) for _ in range(110))
S["Winter"]=dict(
 sky=corners(1000,600)+fl,
 sun=sun(),
 far=corners(1000,200)+peaks([(0,130),(120,60),(200,105),(330,30),(450,110),(560,55),(680,120),(800,40),(920,100),(1000,80)],1000,200),
 near=corners(1000,200)+ridge([(0,178),(300,170),(600,182),(1000,172)],1000,200)+"".join(pine(x,180,random.uniform(70,110),random.uniform(36,50)) for x in [40,90,140,700,760,820,880,950]),
 side=corners(262,120)+"".join(pine(x,112,h,30) for x,h in [(30,60),(65,80),(100,55),(200,70),(235,50)])+"".join(flake(random.uniform(0,262),random.uniform(0,60),2) for _ in range(14)))
# 5 Skyscraper: tall towers with windows (far lighter, near darker), big sunset sun
far="".join(tower(x,top,w,200,False,sp) for x,top,w,sp in [(0,90,60,False),(70,40,50,True),(130,110,70,False),(215,60,45,False),(270,20,55,True),(340,95,60,False),(410,70,40,False),(460,30,65,True),(540,100,55,False),(610,55,50,False),(670,15,60,True),(745,85,60,False),(815,45,50,False),(875,100,55,False),(940,60,60,True)])
near="".join(tower(x,top,w,200,True,False) for x,top,w in [(10,110,55),(75,80,40),(125,130,70),(330,100,50),(395,140,60),(600,95,45),(655,125,70),(870,105,50),(930,135,70)])
S["Skyscraper"]=dict(
 sky=corners(1000,600)+cloud(180,70,0.9)+cloud(700,50,0.7),
 sun=sun(),
 far=corners(1000,200)+far,
 near="F0 "+corners(1000,200)+near,
 side="F0 "+corners(262,120)+"".join(tower(x,t,w,120,True,False) for x,t,w in [(10,50,40),(58,20,34),(100,60,50),(160,30,40),(208,55,44)]))
for k,v in S.items():
    for kk in v:
        if k=="Waterfall" and kk in("near","side"): v[kk]="F0 "+v[kk]
        elif not v[kk].startswith("F0"): v[kk]="F1 "+v[kk]
json.dump(S,open(sys.argv[1],"w"))
print({k:{kk:len(vv) for kk,vv in v.items()} for k,v in S.items()})
