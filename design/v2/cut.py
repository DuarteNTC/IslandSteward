"""Cuts the raccoon out of the final logo along its ink line."""
import numpy as np,cv2
from PIL import Image
from skimage.graph import route_through_array
im=np.array(Image.open("logo.png")).astype(np.float32);al=im[...,3:]/255;flat=im[...,:3]*al+255*(1-al);HH,WW=al.shape[:2]
lum=flat@np.array([.3,.59,.11],np.float32);cost=1+(lum/255)**.8*70;INK=np.array([17,8,8],np.float32);soft=cv2.GaussianBlur(lum,(0,0),2.2)
def snap(p,r=6):
    x,y=p[:2]
    if len(p)>2: return (x,y)
    y0,x0=max(0,y-r),max(0,x-r);w=soft[y0:y+r+1,x0:x+r+1].copy();yy,xx=np.mgrid[y0:y0+w.shape[0],x0:x0+w.shape[1]];w+=((yy-y)**2+(xx-x)**2)*.35;i=np.unravel_index(w.argmin(),w.shape);return (int(x0+i[1]),int(y0+i[0]))
def path(P):
    """points follow the dark line, points marked with a third value are joined straight"""
    Q=[snap(p) for p in P];out=[]
    for (a,b,p,q) in zip(Q,Q[1:]+Q[:1],P,P[1:]+P[:1]):
        if len(p)>2 or len(q)>2: out.append(a);continue
        x0,x1=max(0,min(a[0],b[0])-14),min(WW-1,max(a[0],b[0])+14);y0,y1=max(0,min(a[1],b[1])-14),min(HH-1,max(a[1],b[1])+14)
        r,_=route_through_array(cost[y0:y1+1,x0:x1+1],(a[1]-y0,a[0]-x0),(b[1]-y0,b[0]-x0),fully_connected=True,geometric=True);out+=[(c+x0,q_+y0) for q_,c in r[:-1]]
    return np.array(out,np.int32)
def cut(name,P,grow=1,ink=5,hide=None):
    m=np.zeros((HH,WW),np.uint8);cv2.fillPoly(m,[path(P)],255);k=lambda r:cv2.getStructuringElement(cv2.MORPH_ELLIPSE,(2*r+1,2*r+1));m=cv2.medianBlur(m,7);m=((cv2.GaussianBlur(m.astype(np.float32),(0,0),2.2)>127)*255).astype(np.uint8);m[(al[...,0]<.5)]=0
    s=lambda a:np.clip((cv2.GaussianBlur(a.astype(np.float32),(0,0),1.3)/255-.5)*2.4+.5,0,1)[...,None]
    inner=s(cv2.dilate(m,k(grow)));outer=s(cv2.dilate(m,k(grow+ink)));src=flat.copy()
    # what is left of sky, leaves, gold or paper inside the line becomes ink
    hsv=cv2.cvtColor(flat.astype(np.uint8),cv2.COLOR_RGB2HSV);S_=hsv[...,1]>105;V=hsv[...,2]>38;hue=hsv[...,0];bad=(S_&V&(hue>12)&(hue<150))|(al[...,0]<.98);near=cv2.erode(m,k(9))<128
    b=cv2.dilate((bad&near).astype(np.uint8),k(2))>0;src[b&near]=INK;src=np.where(near[...,None],cv2.GaussianBlur(src,(0,0),.7),src)
    c=INK*(1-inner)+src*inner;o=np.dstack([c,outer[...,0]*255]).clip(0,255).astype(np.uint8);Image.fromarray(o,"RGBA").save(f"cut/{name}.png");print(name,Image.fromarray(o,"RGBA").getbbox())
HEAD=[(503,130,1),(499,150,1),(498,178,1),(501,206,1),(510,233,1),(484,238),(496,252),(478,266),(455,274),(468,293),(434,301),(442,317),(432,327),(447,353),(462,364),(440,376),(468,391),(482,402),(505,408),(540,411),(566,427),(584,446),(620,465),(660,478),(690,484),(716,484),(735,476),(760,466),(790,461),(830,467),(856,479),(885,476),(915,465),(928,452),(950,436),(963,413),(945,393),(953,371),(938,358),(932,348),(962,318),(982,280),(990,230),(1005,200,1),(1005,120,1),(840,120,1),(740,120,1),(600,30,1),(530,30,1),(490,110,1)]
PAWL=[(441,466,1),(446,447,1),(462,425),(490,411),(518,408),(550,418),(576,440),(584,462),(571,486),(548,487),(525,494),(503,498),(484,492),(466,480),(452,479,1)]
PAWR=[(716,518),(716,500),(730,480),(760,466),(790,461),(830,469),(856,486),(868,503,1),(869,520,1),(858,533,1),(835,537,1),(824,551),(804,557),(784,551),(768,548),(752,536),(734,538)]
TAIL=[(893,546),(906,520),(920,489),(947,459),(975,437),(1005,419),(1035,412),(1062,413),(1096,420),(1118,429,1),(1160,440,1),(1190,520,1),(1190,600,1),(1156,612),(1150,617),(1118,640),(1082,665),(1048,690),(1020,697),(1008,680),(992,656),(972,642),(950,628),(936,612),(920,598),(907,586),(909,570)]
for n,p in (("head",HEAD),("pawl",PAWL),("pawr",PAWR),("tail",TAIL)): cut(n,p)
A=12.5;C=(690,420);pad=200
def lay(names,shift=None):
    W=Image.new("RGBA",(WW+2*pad,HH+2*pad))
    for n in names: q=Image.open(f"cut/{n}.png");dx,dy=(shift or {}).get(n,(0,0));W.alpha_composite(q,(pad+dx,pad+dy))
    return W.rotate(A,Image.BICUBIC,center=(C[0]+pad,C[1]+pad))
if __name__=="__main__":
    TS={"tail":(-118,2)};a,b=lay(["tail","head"],TS),lay(["pawl","pawr"]);bb=Image.alpha_composite(a,b).getbbox();print(bb,bb[2]-bb[0],bb[3]-bb[1])
    v=Image.new("RGBA",(bb[2]-bb[0],bb[3]-bb[1]),(110,70,150,255))
    for n,q in (("deskhead",a),("deskpaws",b)): q=q.crop(bb);v.alpha_composite(q);q.save("up/"+n+".png",optimize=True)
    v.save("t_all.png")
    f=lay(["head"]);f=f.crop(f.getbbox());f.resize((200,round(200*f.height/f.width)),Image.LANCZOS).save("up/face.png",optimize=True);print("face",f.size)
    g=Image.open("logo.png");x0,y0,x1,y1=g.getbbox();z=max(x1-x0,y1-y0)+14;q=Image.new("RGBA",(z,z));q.alpha_composite(g.crop((x0,y0,x1,y1)),((z-x1+x0)//2,(z-y1+y0)//2));q.save("icon_full.png");print("icon",z)
    q.resize((640,640),Image.LANCZOS).save("up/icon.png",optimize=True);q.resize((176,176),Image.LANCZOS).save("up/iconsmall.png",optimize=True)
    t=Image.open("cut/tail.png");t=t.crop(t.getbbox());t.save("up/tail.png",optimize=True)
