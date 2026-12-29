"""White paper off the final logo: everything outside the ink line goes, edge colours are taken from the line itself."""
import numpy as np,cv2
from PIL import Image
im=np.array(Image.open("art.png")).astype(np.float32);S=2;big=cv2.resize(im,None,fx=S,fy=S,interpolation=cv2.INTER_CUBIC).clip(0,255);lum=big@np.array([.3,.59,.11],np.float32);mn=big.min(-1);mx=big.max(-1)
H,W=lum.shape
free=((lum>196)&~((mx-mn>70)&(lum<215))).astype(np.uint8);free=cv2.morphologyEx(free,cv2.MORPH_OPEN,np.ones((3,3),np.uint8))
n,l=cv2.connectedComponents(free,connectivity=4);out=(l==l[2,2]).astype(np.uint8)
ins=1-out;ins=cv2.morphologyEx(ins,cv2.MORPH_OPEN,cv2.getStructuringElement(cv2.MORPH_ELLIPSE,(9,9)));n,l,st,_=cv2.connectedComponentsWithStats(ins);ins=(l==1+st[1:,4].argmax()).astype(np.uint8)
n,l,st,_=cv2.connectedComponentsWithStats(1-ins)
print("holes",[tuple(s) for s in st[1:] if s[4]>200])
ins=(cv2.GaussianBlur(ins.astype(np.float32),(0,0),2.2)>.5).astype(np.uint8);d=cv2.distanceTransform(ins,cv2.DIST_L2,5)
a=np.clip((d-1.0)/2.4,0,1)
# colours of the edge come from a few pixels further in
core=(d>5.5).astype(np.uint8);_,lab=cv2.distanceTransformWithLabels(1-core,cv2.DIST_L2,5,labelType=cv2.DIST_LABEL_PIXEL);ys,xs=np.where(core>0);ix=np.zeros(lab.max()+1,np.int64);ix[lab[ys,xs]]=ys*W+xs;src=big.reshape(-1,3)[ix[lab]];src=cv2.GaussianBlur(src,(0,0),1.2)
k=np.clip((5.5-d)/2.5,0,1)[...,None];dark=((src@np.array([.3,.59,.11],np.float32))<lum+6)[...,None];col=np.where(dark,big*(1-k)+src*k,big)
o=np.dstack([col*a[...,None],a*255]);o=cv2.resize(o,(W//S,H//S),interpolation=cv2.INTER_AREA);c=o[...,:3]/np.maximum(o[...,3:]/255,1e-4);Image.fromarray(np.dstack([c,o[...,3]]).clip(0,255).astype(np.uint8),"RGBA").save("logo.png")
r=Image.open("logo.png");print(r.size,r.getbbox())
for n,c in (("dark",(20,14,34)),("pink",(255,0,255))): b=Image.new("RGBA",r.size,c+(255,));b.alpha_composite(r);b.convert("RGB").save(f"chk_{n}.png")
