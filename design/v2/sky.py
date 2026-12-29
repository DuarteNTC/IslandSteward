"""Paints the skies, sea and ground in the colours of the chosen icon. sky.py [name...]"""
import numpy as np,cv2,sys
from PIL import Image
H=lambda h:np.array([int(h[i:i+2],16) for i in (1,3,5)],np.float32)
def noise(w,h,sx,sy,seed):
    r=np.random.default_rng(seed);g=r.random((int(h/sy)+4,int(w/sx)+4)).astype(np.float32);return cv2.resize(g,(int(g.shape[1]*sx),int(g.shape[0]*sy)),interpolation=cv2.INTER_CUBIC)[:h,:w]
def ramp(t,stops):
    o=np.zeros(t.shape+(3,),np.float32);P=[p for p,_ in stops];C=np.array([H(c) for _,c in stops])
    for i in range(3): o[...,i]=np.interp(t,P,C[:,i])
    return o
def ss(a,b,x): x=np.clip((x-a)/(b-a),0,1);return x*x*(3-2*x)
def puffs(im,cs,lo,mid,hi,al=1.,fade=0,seed=2,warp=9):
    """one painted heap: a common body, then the lit upper left of every puff"""
    h,w=im.shape[:2];yy,xx=np.mgrid[0:h,0:w].astype(np.float32);xx=xx+(noise(w,h,31,31,seed)-.5)*warp*2+(noise(w,h,11,11,seed+1)-.5)*warp;yy=yy+(noise(w,h,31,31,seed+2)-.5)*warp*2+(noise(w,h,11,11,seed+3)-.5)*warp
    lo,mid,hi=H(lo),H(mid),H(hi);A=np.zeros((h,w),np.float32);top=min(y-r for _,y,r in cs);bot=max(y for _,y,_ in cs);C=np.ones((h,w,3),np.float32)*mid;t=ss(top,bot,yy)[...,None];C=C*(1-t)+lo*t
    for x,y,r in cs: A=np.maximum(A,1-ss(r-1.6,r+1.6,np.hypot(xx-x,yy-y)))
    for x,y,r in cs:
        d=np.hypot(xx-x,yy-y);a=1-ss(r-1.6,r+1.6,d);l=-((yy-y)*.80+(xx-x)*.60)/r;sh=ss(-.1,.75,-l)*.35;C=C+(lo-C)*(a*sh)[...,None]*(1-ss(r*.2,r,d))[...,None]
        v=a*ss(-.15,.55,l);C=C+((mid+(hi-mid)*.55)-C)*v[...,None];v=a*ss(.45,.92,l+(noise(w,h,17,9,seed+5)-.5)*.3);C=C+(hi-C)*v[...,None]
    if fade: A=A*(1-ss(fade[0],fade[1],yy))
    A=(A*al)[...,None];im[:]=im*(1-A)+C*A
def heap(x,y,w,n,seed,k=.30):
    r=np.random.default_rng(seed);o=[];pk=r.uniform(.35,.65)
    env=lambda t:np.sin(np.pi*np.clip(t,0,1)**(np.log(.5)/np.log(pk)))
    for lay in range(3):
        m=n+3-lay*2
        for i in range(max(3,m)):
            t=(i+r.uniform(.2,.8))/max(3,m);e=env(t);o.append((x+w*(.06*lay+t*(1-.12*lay)),y-w*k*e*(1-.30*lay)*r.uniform(.72,1.05),w*r.uniform(.055,.095)*(.55+.75*e)*(1+.12*lay)))
    return o
def star(im,x,y,r):
    h,w=im.shape[:2];yy,xx=np.mgrid[0:h,0:w].astype(np.float32);u=np.abs(xx-x)/r;v=np.abs(yy-y)/r;s=np.sqrt(u)+np.sqrt(v);a=1-ss(.90,1.0,s);g=np.exp(-((u*u+v*v)*2.2))*.5
    im[:]=im+(H("#ffb648")-im)*(g*.75)[...,None];c=ramp(np.clip(s,0,1),[(0,"#fffef0"),(.6,"#ffeaa0"),(1,"#f6b045")]);im[:]=im*(1-a[...,None])+c*a[...,None]
def dots(im,n,seed,ymax,x0=0):
    r=np.random.default_rng(seed)
    for _ in range(n):
        x,y=int(r.uniform(x0,im.shape[1]-3)),int(r.uniform(3,ymax));q=r.uniform(.3,.9);im[y:y+2,x:x+2]=im[y:y+2,x:x+2]*(1-q)+H("#fff3cf")*q
def hills(im,y,amp,c0,c1,seed):
    h,w=im.shape[:2];n=noise(w,1,w/7,1,seed)[0]*amp+noise(w,1,w/19,1,seed+1)[0]*amp*.35;yy=np.arange(h)[:,None];a=ss(-1.5,1.5,yy-(y-n[None,:]))[...,None];t=np.clip((yy-(y-n[None,:]))/amp,0,1)[...,None];im[:]=im*(1-a)+(H(c0)*(1-t)+H(c1)*t)*a
def sea(im,y0,cs,line,seed=5,strength=.8,edge=None):
    h,w=im.shape[:2];yy,xx=np.mgrid[0:h,0:w].astype(np.float32);e=y0+(edge(xx[0]) if edge else 0)*np.ones(w,np.float32);t=np.clip((yy-e)/(h-y0),0,1);A=ss(-1.2,1.2,yy-e)[...,None]
    c=ramp(t,cs);p=1/(.16+t*1.1);u=(xx-w*.5)*p*.011;v=p*7.5
    rg=np.random.default_rng(seed);G=rg.random((64,64)).astype(np.float32);G=np.tile(G,(2,2))
    def n2(a,b): return cv2.remap(np.tile(G,(1,1)),(a%64).astype(np.float32),(b%64).astype(np.float32),cv2.INTER_CUBIC)
    n=n2(u*.9+40,v*1.1)*.65+n2(u*1.9+9,v*2.2+7)*.35;l=1-ss(.012,.050,np.abs(n-.5));d=1-ss(.02,.10,np.abs(n-.36));c=c*(1-(d*.16)[...,None])+H(cs[0][1])*0;c=c+(H(line)-c)*(l*strength*(.35+.65*t))[...,None]
    im[:]=im*(1-A)+c*A;f=(1-ss(2.5,5,np.abs(yy-e-2)))*.85;im[:]=im+(H("#f2fbff")-im)*(f*(.55+.45*noise(w,h,26,h,seed)))[...,None]
def grain(im,k,seed): im+=((noise(im.shape[1],im.shape[0],22,9,seed)-.5)*k)[...,None]
def save(n,im,q=90): grain(im,5,3);Image.fromarray(im.clip(0,255).astype(np.uint8)).save(f"sky/{n}.jpg",quality=q,optimize=True);print(n,im.shape)
def base(w,h,stops,ax=0.,ay=1.): yy,xx=np.mgrid[0:h,0:w].astype(np.float32);t=(xx/w*ax+yy/h*ay);t=(t-t.min())/(t.max()-t.min());return ramp(t,stops)
def night():
    w,h=1512,386;im=base(w,h,[(0,"#101a42"),(.42,"#1b2f74"),(.72,"#2a63c4"),(1,"#5fb4f7")],.62,.62);dots(im,90,2,230)
    puffs(im,heap(620,400,420,8,4),"#3f7fd0","#76b4f0","#b8dcfb",al=.75,fade=(330,470));puffs(im,heap(930,410,620,11,8),"#5d9fe6","#a3d2fa","#eef8ff",fade=(350,480))
    for s in ((930,60,30),(1010,128,17),(850,110,13),(660,300,12)): star(im,*s)
    save("night",im)
def day():
    w,h=1512,386;im=base(w,h,[(0,"#6fbdf8"),(.5,"#a9dafc"),(1,"#e6f6ff")]);puffs(im,heap(-60,330,560,10,3),"#b9def8","#e3f3fe","#ffffff",fade=(300,350));puffs(im,heap(640,320,520,9,7),"#a8d5f7","#def1fe","#ffffff",fade=(300,350));puffs(im,heap(1150,330,440,8,9),"#b2dbf8","#e6f5ff","#ffffff",fade=(300,350))
    hills(im,336,36,"#8fc2ee","#a9d3f3",12);sea(im,322,[(0,"#4fb2ef"),(1,"#1f83d6")],"#d9f4ff");save("day",im)
def plum():
    w,h=1576,560;im=base(w,h,[(0,"#221338"),(.45,"#3a2262"),(.8,"#6a4596"),(1,"#a47ac2")],.15,.95);dots(im,120,9,330);puffs(im,heap(-80,470,700,11,31),"#54357f","#8059a8","#b48fce",al=.8,fade=(420,560));puffs(im,heap(760,480,800,12,33),"#5d3d8a","#9068b6","#cbaade",al=.85,fade=(420,560))
    for s in ((1500,90,26),(1440,190,13)): star(im,*s)
    save("plum",im)
def ring():
    w,h=1520,800;im=base(w,h//1,[(0,"#0f1a44"),(.30,"#1a3180"),(.46,"#2d6fd2"),(.58,"#7cc6fb"),(1,"#7cc6fb")],.10,.95);dots(im,110,2,250);puffs(im,heap(-60,446,520,9,41,.13),"#5fa6ea","#a8d6fb","#eef8ff",al=.9,fade=(410,470));puffs(im,heap(560,440,520,9,44),"#5fa6ea","#a8d6fb","#f2faff",al=.9,fade=(410,470));puffs(im,heap(1080,430,560,10,46),"#6cb0ee","#b2dbfc","#f6fcff",fade=(410,470))
    hills(im,452,52,"#3f86d8","#5b9ee4",12);sea(im,440,[(0,"#2b8fe0"),(.3,"#1765b6"),(1,"#0d3b7c")],"#bfe9ff",strength=.34)
    for s in ((760,70,26),(850,150,14),(1470,120,20)): star(im,*s)
    save("ring",im)
if __name__=="__main__":
    for n in sys.argv[1:] or ["night","day","plum","ring"]: globals()[n]()
