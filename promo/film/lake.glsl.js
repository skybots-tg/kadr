// A mountain lake drawn from scratch, so the demo pages need nobody's photographs.
// Lake.make(canvas, {seed, cam, light, cabin}) → draw(time)
const Lake = (() => {
  const frag = `#version 300 es
precision highp float; precision highp int;
uniform vec2 R; uniform float T, SEED, CABIN, WARM, SNOW; uniform vec3 CAM, SUN; uniform vec2 LOOK; uniform float FOV, FOG, DUSK;
out vec4 O;
#define SAT(x) clamp(x,0.,1.)
// in whole numbers: with fractions neighbouring cells round differently and seams show
float h1(vec2 p){ uvec2 q=uvec2(ivec2(floor(p)))*uvec2(1597334673u,3812015801u); uint n=(q.x^q.y)*1597334673u; n^=n>>15; n*=2246822519u; n^=n>>13; return float(n>>8)/16777216.; }
vec3 nd(vec2 x){ vec2 i=floor(x),f=fract(x),u=f*f*f*(f*(f*6.-15.)+10.),du=30.*f*f*(f*(f-2.)+1.);
  float a=h1(i),b=h1(i+vec2(1,0)),c=h1(i+vec2(0,1)),d=h1(i+vec2(1,1));
  return vec3(a+(b-a)*u.x+(c-a)*u.y+(a-b-c+d)*u.x*u.y, du*(vec2(b-a,c-a)+(a-b-c+d)*u.yx)); }
float n2(vec2 p){ return nd(p).x; }
const mat2 M=mat2(.8,-.6,.6,.8);
float fbm(vec2 p){ float s=0.,a=.5; for(int i=0;i<5;i++){ s+=a*n2(p); p=M*p*2.03; a*=.5; } return s; }

// mountains: octaves are damped where it is already steep, which carves ridges and valleys
float peaks(vec2 p,int oct){ p=p*.0042+SEED; float a=0.,b=1.; vec2 d=vec2(0);
  for(int i=0;i<oct;i++){ vec3 n=nd(p); d+=n.yz; a+=b*n.x/(1.+dot(d,d)); b*=.5; p=M*p*2.; } return a; }
float valley(vec2 p){ float c=26.*sin(p.y*.006+SEED)+8.*sin(p.y*.021);
  return max(smoothstep(46.,330.,abs(p.x-c)), smoothstep(430.,980.,p.y)*.95); }
float spit(vec2 p){ vec2 q=(p-vec2(-17.,78.))*vec2(.62,1.); float d=length(q)+3.*(n2(p*.12)-.5); return 5.4*smoothstep(20.,3.,d); }
float ground(vec2 p,int oct){ float v=valley(p); float h=-7.+v*(24.+225.*peaks(p,oct)*v)+5.*(n2(p*.03)-.5)*smoothstep(.0,.15,v);
  return CABIN>.5?max(h,-3.+spit(p)):h; }
float forest(vec2 p,float g){ float f=smoothstep(1.2,4.,g)*smoothstep(118.,64.,g+26.*fbm(p*.03));
  if(CABIN>.5&&DUSK>.5&&length(p-vec2(-17.,80.))<30.) return 0.;
  if(CABIN>.5){ float c=length((p-vec2(-17.,74.))*vec2(1.,.9)); f*=smoothstep(8.5,12.,c); f=max(f,.80*smoothstep(1.,1.8,g)*smoothstep(77.5,80.,p.y)*smoothstep(17.,14.,length(p-vec2(-17.,84.)))); f=max(f,.62*smoothstep(.9,1.5,g)*smoothstep(2.6,2.,length(p-vec2(-28.5,75.)))); } return p.y<110.&&abs(p.x+17.)<24.&&CABIN>.5?f:f*smoothstep(.22,.42,fbm(p*.022+7.)); }
// pines: a cone in every cell of a loose grid
float trees(vec2 p,float g,out float id){ id=0.; float f=forest(p,g); if(f<.02) return 0.; float s=5.2; vec2 c=floor(p/s); float m=0.;
  for(int j=-1;j<=1;j++)for(int i=-1;i<=1;i++){ vec2 q=c+vec2(i,j); float r=h1(q+3.1),r2=h1(q+9.7); vec2 o=(q+.5+.62*(vec2(r,r2)-.5))*s; float up=smoothstep(r2*.85,r2*.85+.12,f); // fewer trees towards the rock, not shorter ones
    float H=(6.+8.*r2)*up; float k=length(p-o)/((1.35+1.05*r)*(.6+.4*up));
    float t=H*(1.-k); t+=(DUSK>.5?.16:.45)*sin(t*4.2+r*9.)*smoothstep(1.,.45,k)*smoothstep(.06,.3,k); if(t>m){ m=t; id=r; } } return m; }
float land(vec2 p,int oct,out float id){ float g=ground(p,oct); return g+trees(p,g,id); }

float box(vec3 p,vec3 b){ vec3 q=abs(p)-b; return length(max(q,0.))+min(max(q.x,max(q.y,q.z)),0.); }
const vec3 CP=vec3(-17.,2.15,73.);
vec3 toCab(vec3 p){ p-=CP; float a=-.42; p.xz=mat2(cos(a),-sin(a),sin(a),cos(a))*p.xz; return p; }
float pine(vec3 p,float H,float s){ float y=p.y/H; if(length(p.xz)>H*.34) return length(p.xz)-H*.30; float a=atan(p.x,p.z);
  float tier=fract(y*(H*.95)+.10*sin(a*4.+s)+.05*sin(a*9.-s*2.)), r=H*.215*pow(SAT(1.-y),.92)*(.52+.48*(1.-tier))*(1.+.16*sin(a*11.+s*3.+floor(y*H*.95)*2.1)*(1.-tier));
  float d=(length(p.xz)-r)*.42; return max(max(d,p.y-H),min(.35-p.y,length(p.xz)-.16)); }
float pines(vec3 w){ float d=pine(w-vec3(-26.2,1.7,77.),7.2,1.); d=min(d,pine(w-vec3(-23.9,1.8,80.),9.6,4.)); d=min(d,pine(w-vec3(-9.6,1.9,77.5),8.0,2.)); d=min(d,pine(w-vec3(-7.0,1.6,79.),11.2,7.)); return min(d,pine(w-vec3(-11.8,1.9,82.),9.0,9.)); }
float cabin(vec3 w,out float m){ vec3 p=toCab(w); m=0.; float d=box(p-vec3(0,1.6,0),vec3(4.2,1.9,2.9));
  vec3 q=p-vec3(0,3.5,0); float gable=max(abs(q.z)*.72+q.y*.70-2.05,max(-q.y,abs(q.x)-4.2)); d=min(d,gable);
  float roof=max(abs(abs(q.z)*.72+q.y*.70-2.22)-.13,max(-q.y-.75,abs(q.x)-4.85)); if(roof<d){ d=roof; m=1.; }
  float ch=box(p-vec3(2.1,5.6,.7),vec3(.42,1.5,.42)); if(ch<d){ d=ch; m=2.; }
  float deck=box(p-vec3(0,-.45,-4.1),vec3(4.6,.12,1.5)); deck=min(deck,box(p-vec3(-1.5,-1.55,-10.),vec3(.95,.09,6.4)));
  vec3 s=p-vec3(-1.5,-2.2,-5.); s.z=mod(s.z,3.)-1.5; float post=max(box(vec3(abs(s.x)-.8,s.y,s.z),vec3(.1,.95,.1)),abs(p.z+10.)-6.3); deck=min(deck,post);
  if(deck<d){ d=deck; m=3.; } if(DUSK>.5){ float t=pines(w); if(t<d){ d=t; m=4.; } } return d; }
float windows(vec3 w){ vec3 p=toCab(w); vec2 a=abs(vec2(abs(p.x+.0)-2.35,p.y-1.75))-vec2(.92,.78); float f=step(max(a.x,a.y),0.)*step(p.z,-2.8);
  vec2 g=abs(vec2(abs(p.x)-2.35,p.y-1.75)); f*=1.-step(g.x,.05)*.85; f*=1.-step(g.y,.05)*.85;
  vec2 b=abs(vec2(p.z,p.y-1.8))-vec2(.9,.7); f=max(f,step(max(b.x,b.y),0.)*step(4.1,p.x)*(1.-step(abs(p.z),.05)*.85)); return f; }
float door(vec3 w){ vec3 p=toCab(w); vec2 a=abs(vec2(p.x,p.y-1.1))-vec2(.6,1.3); return step(max(a.x,a.y),0.)*step(p.z,-2.8); }

// how much a direction looks towards the place where the sun has gone down
float west(vec3 d){ return .5+.5*dot(normalize(d.xz+1e-5),normalize(SUN.xz)); }
vec3 duskSky(vec3 d){ float y=max(d.y,0.), w=west(d); w*=w;
  vec3 c=mix(vec3(.016,.036,.076),vec3(.075,.135,.205),exp(-y*3.0));
  c+=mix(vec3(.045,.060,.085),vec3(.36,.245,.185),w)*exp(-y*mix(9.,7.,w)); c+=vec3(.95,.47,.20)*w*w*exp(-y*19.);
  vec2 q=d.xz/(d.y+.14)*1.1+vec2(T*.004,0.); float k=smoothstep(.48,.82,fbm(q*vec2(.45,1.9)+SEED))*smoothstep(.02,.12,y);
  c=mix(c,mix(vec3(.040,.062,.098),vec3(.42,.255,.20),w*exp(-y*4.)),k*.6);
  return c; }
vec3 sky(vec3 d){ if(DUSK>.5) return duskSky(d); float y=max(d.y,0.); float s=SAT(dot(d,SUN));
  vec3 lo=mix(vec3(.72,.80,.86),vec3(1.,.80,.62),WARM), hi=mix(vec3(.22,.42,.66),vec3(.30,.44,.62),WARM);
  vec3 c=mix(lo,hi,1.-exp(-y*3.6)); c+=mix(vec3(1.,.93,.8),vec3(1.,.62,.32),WARM)*(.38*pow(s,7.)+.5*pow(s,60.));
  vec2 q=d.xz/(d.y+.16)*1.15+vec2(T*.006,0.); float k=fbm(q*vec2(.7,1.5)+SEED); k=smoothstep(.47,.78,k)*smoothstep(.015,.16,y);
  vec3 cc=mix(vec3(.93,.95,.98),vec3(1.,.86,.76),WARM)*(.92+.35*pow(s,4.)); return mix(c,cc,k*.72); }

float march(vec3 o,vec3 d,float tmax,int n,int oct,out float id){ float t=1.,h=0.; id=0.;
  for(int i=0;i<n;i++){ vec3 p=o+d*t; if(p.y>250.&&d.y>0.) return -1.; h=p.y-land(p.xz,oct,id); if(h<.0012*t) return t; t+=max(.02,h*(p.y>40.?.42:.30)); if(t>tmax) return -1.; } return h>.02*t?-1.:t; } // out of steps far from anything: sky
float shadow(vec3 o,vec3 d){ float r=1.,t=.8,id; for(int i=0;i<48;i++){ vec3 p=o+d*t; float h=p.y-land(p.xz,4,id); r=min(r,14.*h/t); t+=clamp(h*.6,.5,16.); if(r<.0||p.y>230.) break; } 
  if(CABIN>.5){ float m; t=.4; for(int i=0;i<24;i++){ float h=cabin(o+d*t,m); r=min(r,10.*h/t); t+=clamp(h,.1,3.); if(r<0.||t>40.) break; } } return SAT(r); }
vec3 fogged(vec3 c,vec3 o,vec3 d,float t){ float s=SAT(dot(d,SUN)); float f=1.-exp(-pow(t*.00086*FOG,1.45)); float y=o.y+d.y*t; float low=(1.-exp(-t*.0032))*exp(-max(y,0.)*.055)*(.5+.5*fbm(vec2((o+d*t).x*.012+T*.02,(o+d*t).z*.012)));
  if(DUSK>.5){ float w=west(d); vec3 fd=mix(vec3(.050,.086,.134),vec3(.215,.205,.225),w*w*w*w); return mix(c,fd,SAT(f*1.15+low*.62*FOG)); }
  vec3 fc=mix(mix(vec3(.60,.70,.80),vec3(.80,.72,.70),WARM),mix(vec3(1.,.95,.86),vec3(1.,.74,.50),WARM),pow(s,5.)*.8); return mix(c,fc,SAT(f+low*.40*FOG)); }

vec3 shadeLand(vec3 p,vec3 d,float t,float id){ vec2 e=vec2(max(.05,.0011*t),0.); float a,b; 
  float g=ground(p.xz,9), tr=p.y-g; vec3 n=normalize(vec3(land(p.xz-e.xy,9,a)-land(p.xz+e.xy,9,b),2.*e.x,land(p.xz-e.yx,9,a)-land(p.xz+e.yx,9,b)));
  vec3 gn=normalize(vec3(ground(p.xz-vec2(2,0),9)-ground(p.xz+vec2(2,0),9),4.,ground(p.xz-vec2(0,2),9)-ground(p.xz+vec2(0,2),9)));
  vec3 rock=mix(vec3(.20,.19,.19),vec3(.36,.33,.31),fbm(p.xz*.05+p.y*.08)), grass=mix(vec3(.13,.17,.07),vec3(.27,.25,.11),fbm(p.xz*.11));
  vec3 c=mix(rock,grass,smoothstep(.62,.84,gn.y)*smoothstep(120.,60.,p.y)); 
  float sn=smoothstep(SNOW,SNOW+46.,p.y+34.*(fbm(p.xz*.03)-.5))*smoothstep(.42,.70,gn.y); c=mix(c,vec3(.88,.91,.96),sn);
  c=mix(c,vec3(.33,.30,.25),smoothstep(.9,.1,g)*step(tr,.05)); 
  float isT=smoothstep(.1,.5,tr); c=mix(c,mix(vec3(.030,.062,.040),vec3(.085,.115,.050),id*id)*(.55+.09*tr),isT); 
  float dif=SAT(dot(n,SUN)), sh=dif>0.&&t<900.?shadow(p+n*.15,SUN):1.; float amb=.5+.5*n.y;
  vec3 sc=mix(vec3(1.9,1.75,1.5),vec3(2.5,1.62,.98),WARM); vec3 l=sc*dif*sh+mix(vec3(.36,.46,.60),vec3(.38,.42,.54),WARM)*amb+sc*.13*SAT(dot(n,normalize(vec3(-SUN.x,.2,-SUN.z)))); 
  if(DUSK>.5){ l=vec3(.060,.098,.150)*(.35+.65*n.y)+vec3(.30,.17,.11)*SAT(dot(n,normalize(vec3(SUN.x,.12,SUN.z)))*.6+.1);
    if(CABIN>.5){ vec3 v=CP+vec3(-1.5,.4,-4.4)-p; float q=dot(v,v); l+=vec3(1.9,.86,.27)*(.35+.65*SAT(dot(n,normalize(v))))*2.6/(2.+q*.42); } }
  l*=mix(1.,.55+.45*SAT(tr*.16),isT); return c*l; }
vec3 shadeCabin(vec3 p,vec3 d,float m){ vec2 e=vec2(.01,0); float k; vec3 n=normalize(vec3(cabin(p+e.xyy,k)-cabin(p-e.xyy,k),cabin(p+e.yxy,k)-cabin(p-e.yxy,k),cabin(p+e.yyx,k)-cabin(p-e.yyx,k)));
  vec3 q=toCab(p); vec3 wood=vec3(.34,.105,.065)*(.78+.3*n2(vec2(q.x*7.,q.y*.7)))*(.72+.28*smoothstep(.0,.10,abs(fract(q.x*2.1)-.5)));
  vec3 c=m<.5?wood:m<1.5?vec3(.085,.09,.10)*(.8+.4*n2(q.xz*4.)):m<2.5?vec3(.36,.33,.31):m<3.5?vec3(.40,.32,.24)*(.7+.4*step(.12,fract(q.z*2.4))):vec3(.045,.062,.048);
  float dif=SAT(dot(n,SUN))*shadow(p+n*.05,SUN); vec3 l=mix(vec3(1.9,1.75,1.5),vec3(2.5,1.62,.98),WARM)*dif+vec3(.42,.48,.60)*(.55+.45*n.y);
  if(DUSK>.5){ l=vec3(.085,.125,.185)*(.55+.45*n.y)+vec3(.30,.17,.11)*SAT(dot(n,normalize(vec3(SUN.x,.1,SUN.z)))*.6+.05); if(m>2.5&&m<3.5&&q.z<-2.5) l+=vec3(1.7,.76,.24)*1.5*exp(-.28*max(0.,-q.z-2.9))*SAT(n.y+.2); }
  c*=l; if(m<.5){ vec2 a=abs(vec2(abs(q.x)-2.35,q.y-1.75))-vec2(1.10,.96); if(q.z<-2.8&&max(a.x,a.y)<0.) c=vec3(.82,.80,.76)*l*.8; if(door(p)>.5) c=vec3(.10,.17,.17)*l;
    float w=windows(p); c=mix(c,(DUSK>.5?vec3(2.5,1.06,.27)*(.45+.75*SAT(1.-abs(q.y-1.25)*.75)):vec3(2.3,1.30,.52))*(.85+.25*n2(q.xy*2.)),w); } return c; }

vec3 world(vec3 o,vec3 d,int n,bool cab,out float t,out bool hitW){ hitW=false; float id; t=march(o,d,2100.,n,n>200?8:6,id); float tc=-1.,m=0.;
  if(cab&&CABIN>.5){ float s=max(1.,distance(o,CP)-24.); for(int i=0;i<150;i++){ float h=cabin(o+d*s,m); if(h<.004){ tc=s; break; } s+=h*.8; if(s>distance(o,CP)+30.) break; } }
  float tw=d.y<0.?-o.y/d.y:-1.; float L=t>0.?t:1e5;
  if(tc>0.&&tc<L&&(tw<0.||tc<tw)){ t=tc; return fogged(shadeCabin(o+d*tc,d,m),o,d,tc); }
  if(tw>0.&&tw<L){ t=tw; hitW=true; return vec3(0); }
  if(t<0.){ t=1e5; return sky(d); } return fogged(shadeLand(o+d*t,d,t,id),o,d,t); }

vec3 shot(vec2 uv){ vec3 o=CAM; float cy=cos(LOOK.x),sy=sin(LOOK.x),cp=cos(LOOK.y),sp=sin(LOOK.y); vec3 d=normalize(vec3(uv*FOV,1.)); d=vec3(d.x,d.y*cp+d.z*sp,-d.y*sp+d.z*cp); d=vec3(d.x*cy+d.z*sy,d.y,-d.x*sy+d.z*cy);
  float t; bool w; vec3 c=world(o,d,340,true,t,w);
  if(w){ vec3 p=o+d*t; vec2 q=p.xz; float far=1./(1.+t*.018); 
    float calm=smoothstep(.35,.7,fbm(q*vec2(.012,.03)+vec2(T*.02,0.))); float a=(.006+.030*calm)*(.35+.65*far);
    vec2 g=vec2(0); vec2 r=q*vec2(.55,1.25); float am=1.; for(int i=0;i<4;i++){ g+=am*(nd(r+vec2(T*.55,T*.34)*(1.+float(i)*.45)).yz); r=M*r*1.9; am*=.55; } 
    vec3 n=normalize(vec3(-g.x*a,1.,-g.y*a*1.7)); vec3 rd=reflect(d,n); rd.y=abs(rd.y)+.002; float t2; bool w2; vec3 rc=world(p+vec3(0,.02,0),normalize(rd),170,true,t2,w2);
    float fr=.04+.96*pow(1.-SAT(dot(-d,n)),5.); fr=mix(fr,1.,.42); float dep=SAT((0.-ground(q,5))*.22); vec3 deep=mix(vec3(.15,.17,.13),mix(vec3(.018,.062,.075),vec3(.04,.075,.09),WARM),dep); if(DUSK>.5) deep=vec3(.008,.016,.032);
    c=mix(deep,rc*.93,fr); c=fogged(c,o,d,t*.8); }
  return c; }
void main(){ vec3 c=vec3(0); const int A=2; for(int j=0;j<A;j++)for(int i=0;i<A;i++){ vec2 u=(gl_FragCoord.xy+(vec2(i,j)+.5)/float(A)-.5*R)/R.y*2.; c+=min(shot(u),vec3(3.)); } c/=float(A*A);
  c*=DUSK>.5?1.12:.93; c=mix(vec3(.30),c,1.12); c=max(c,vec3(0)); c=(c*(2.51*c+.03))/(c*(2.43*c+.59)+.14); c=pow(SAT3(c),vec3(1./2.2)); 
  c=mix(vec3(dot(c,vec3(.3,.59,.11))),c,DUSK>.5?1.04:1.16); vec2 v=gl_FragCoord.xy/R-.5; c*=1.-.30*dot(v,v); c+=(h1(gl_FragCoord.xy)-.5)*.012; O=vec4(c,1); }`.replace(/SAT3\(c\)/, 'clamp(c,vec3(0),vec3(1))');

  const deg = Math.PI / 180;
  function make(canvas, o) {
    const g = canvas.getContext('webgl2', { preserveDrawingBuffer: true, antialias: false });
    const p = g.createProgram();
    for (const [type, src] of [[g.VERTEX_SHADER, '#version 300 es\nin vec2 a; void main(){ gl_Position=vec4(a,0,1); }'], [g.FRAGMENT_SHADER, frag]]) {
      const s = g.createShader(type); g.shaderSource(s, src); g.compileShader(s);
      if (!g.getShaderParameter(s, g.COMPILE_STATUS)) throw new Error(g.getShaderInfoLog(s));
      g.attachShader(p, s);
    }
    g.linkProgram(p); g.useProgram(p);
    g.bindBuffer(g.ARRAY_BUFFER, g.createBuffer()); g.bufferData(g.ARRAY_BUFFER, new Float32Array([-1, -1, 3, -1, -1, 3]), g.STATIC_DRAW);
    const a = g.getAttribLocation(p, 'a'); g.enableVertexAttribArray(a); g.vertexAttribPointer(a, 2, g.FLOAT, false, 0, 0);
    const u = n => g.getUniformLocation(p, n), c = Object.assign({ seed: 3.7, cam: [0, 5.2, 0], look: [-2, 5], fov: .52, sun: [38, 17], warm: 1, snow: 62, fog: 1, cabin: 1, dusk: 0 }, o);
    const az = c.sun[0] * deg, el = c.sun[1] * deg;
    g.uniform1f(u('SEED'), c.seed); g.uniform1f(u('CABIN'), c.cabin); g.uniform1f(u('WARM'), c.warm); g.uniform1f(u('SNOW'), c.snow); g.uniform1f(u('FOV'), c.fov); g.uniform1f(u('FOG'), c.fog); g.uniform1f(u('DUSK'), c.dusk);
    g.uniform3f(u('CAM'), ...c.cam); g.uniform2f(u('LOOK'), c.look[0] * deg, c.look[1] * deg);
    g.uniform3f(u('SUN'), Math.sin(az) * Math.cos(el), Math.sin(el), Math.cos(az) * Math.cos(el));
    return t => {
      // in strips: one long draw call would trip the driver's watchdog
      const W = canvas.width, H = canvas.height, n = Math.ceil(H / 240);
      g.viewport(0, 0, W, H); g.uniform2f(u('R'), W, H); g.uniform1f(u('T'), t); g.enable(g.SCISSOR_TEST);
      for (let i = 0; i < n; i++) { g.scissor(0, Math.floor(i * H / n), W, Math.ceil(H / n) + 1); g.drawArrays(g.TRIANGLES, 0, 3); g.finish(); }
    };
  }
  return { make };
})();
