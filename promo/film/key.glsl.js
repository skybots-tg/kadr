// The PrtSc key, close up: a small path tracer (WebGL2). Key.make(canvas) gives draw({press, orbit, focus, spp, ...}).
// One unit is a centimetre. The keys stand on y = 0, x goes right, z towards the viewer.
const Key = (() => {
  const VS = `#version 300 es
in vec2 p; void main(){ gl_Position=vec4(p,0,1); }`;
  const FS = `#version 300 es
precision highp float; precision highp int; precision highp sampler2D;
uniform vec2 R; uniform int FRAME, N; uniform vec3 CAM, AT; uniform float FOV, APERTURE, FOCUS, PRESS0, PRESS1, GLOW, LIGHT; uniform sampler2D LEGEND; uniform sampler2D SUM; uniform float NEED; uniform vec2 SHIFT;
out vec4 O;
#define PI 3.14159265
uint S;
float rnd(){ S=S*747796405u+2891336453u; uint w=((S>>((S>>28u)+4u))^S)*277803737u; return float((w>>22u)^w)/4294967296.; }
float PRESS;

// where the keys are: row, first cell's shift
const float PX=1.90, PZ=1.86;
float shift(float r){ return r<.5?0.:r<1.5?.42:r<2.5?.90:1.25; }
// distance to the key of this cell; id = (column, row)
float keyAt(vec3 p,vec2 id,float wide){
  bool me=id==vec2(0.);
  p.y+=me?PRESS*.17:0.;
  float h=.40, y=clamp(p.y/h,0.,1.);
  vec2 half_=vec2(.80+wide*PX*.5,.775)-.045*y;                      // the sides lean in
  float dish=.030*(1.-smoothstep(0.,1.1,length(p.xz/vec2(1.+wide*.9,1.))));
  vec2 q=abs(p.xz)-half_+.17; float d2=length(max(q,0.))+min(max(q.x,q.y),0.)-.17;
  float dy=abs(p.y-h*.5+dish*.5)-(h*.5-dish*.5);
  float e=.045; vec2 w=vec2(d2,dy)+e; return min(max(w.x,w.y),0.)+length(max(w,0.))-e; }
vec2 cell(vec3 p,out vec3 q,out float wide){
  float r=clamp(round(p.z/PZ),-0.,4.); float x=p.x/PX-shift(r); float c=round(x); wide=0.; float cx=c;
  if(r==1.&&x>.5){ c=1.; cx=1.5; wide=1.; if(x>2.5){ c=9.; cx=99.; } }        // Backspace is two keys wide
  if(r==0.&&c>2.) { c=9.; cx=99.; } if(r==2.&&c>1.) { c=9.; cx=99.; }
  q=vec3(p.x-(cx+shift(r))*PX,p.y,p.z-r*PZ); return vec2(c,r); }
float map(vec3 p){
  vec3 q; float wide; vec2 id=cell(p,q,wide);
  float d=9.; float lim=.13;
  if(abs(q.x)<50.){ d=keyAt(q,id,wide); vec2 b=vec2(PX*(.5+wide*.5),PZ*.5)-abs(q.xz); lim=max(min(b.x,b.y),0.)+.10; }
  else lim=.25;
  d=min(d,lim);
  vec2 w=vec2(p.y+.02,-(p.z+1.42))+.09; return min(d,min(max(w.x,w.y),0.)+length(max(w,0.))-.09); }  // the case ends behind the top row
vec3 normal(vec3 p){ vec2 e=vec2(.0012,0); return normalize(vec3(map(p+e.xyy)-map(p-e.xyy),map(p+e.yxy)-map(p-e.yxy),map(p+e.yyx)-map(p-e.yyx))); }
float march(vec3 o,vec3 d){
  float t=0.; if(o.y>.45){ if(d.y>=0.) return -1.; t=(.45-o.y)/d.y; }
  for(int i=0;i<110;i++){ vec3 p=o+d*t; if(p.y>.46&&d.y>0.) return -1.; float h=map(p); if(h<.0006+.00002*t) return t; t+=h*.92; if(t>90.) return -1.; } return t; }

// softboxes: brighter in the middle, as real ones are
float box(vec3 o,vec3 d,vec3 c,vec3 n,vec3 u,vec2 s){ float k=dot(d,n); if(k>-1e-4) return 0.; float t=dot(c-o,n)/k; if(t<0.) return 0.; vec3 h=o+d*t-c; vec3 v=cross(n,u); vec2 q=abs(vec2(dot(h,u),dot(h,v)))/s; 
  float e=smoothstep(1.,.72,q.x)*smoothstep(1.,.35,q.y); return e; }
vec3 lights(vec3 o,vec3 d){
  vec3 c=vec3(.0035,.0040,.0052)*(1.+1.5*max(d.y,0.));
  c+=vec3(1.,.985,.96)*5.2*LIGHT*box(o,d,vec3(-3.+SHIFT.x,15.,-19.),normalize(vec3(.12,-.62,.78)),vec3(1,0,0),vec2(15.,4.6));    // the big one behind
  c+=vec3(.72,.84,1.)*2.6*LIGHT*box(o,d,vec3(21.,8.,2.+SHIFT.y),normalize(vec3(-.92,-.38,-.05)),vec3(0,0,1),vec2(9.,1.7));        // a thin cold one on the right
  return c; }

vec3 ggx(vec3 n,vec3 v,float a){ float u=rnd(),w=rnd(); float ct=sqrt((1.-u)/(1.+(a*a-1.)*u)),st=sqrt(max(0.,1.-ct*ct)),ph=2.*PI*w; vec3 t=normalize(abs(n.y)<.9?cross(n,vec3(0,1,0)):cross(n,vec3(1,0,0))),b=cross(n,t); return normalize(t*st*cos(ph)+b*st*sin(ph)+n*ct); }
vec3 cosine(vec3 n){ float a=2.*PI*rnd(),z=2.*rnd()-1.,r=sqrt(1.-z*z); return normalize(n+vec3(r*cos(a),r*sin(a),z)*.999); }
float g1(float c,float a){ float k=a*a; return 2.*c/(c+sqrt(k+(1.-k)*c*c)); }

vec3 trace(vec3 o,vec3 d){
  vec3 sum=vec3(0),k=vec3(1);
  for(int b=0;b<4;b++){
    float t=march(o,d); if(t<0.){ sum+=k*lights(o,d); break; }
    vec3 p=o+d*t,n=normal(p),q; float wide; vec2 id=cell(p,q,wide); bool deck=p.y<.0||p.z<-1.2;
    float rough=.36,ink=0.; vec3 alb=vec3(.021,.0215,.023); float f0=.045;
    if(deck){ alb=vec3(.006); rough=.38; f0=.045;
      // light from under the keys leaks through the gaps
      float g=exp(-15.*max(0.,keyAt(vec3(q.x,.2,q.z),id,wide))+.4); if(abs(q.x)<50.) sum+=k*vec3(.80,.90,1.)*GLOW*.55*g; }
    else if(n.y>.75){
      vec2 uv=vec2(q.x/(1.6+wide*PX),q.z/1.55)+.5; float col=id.y*4.+ (id.x+2.); 
      if(id.x>=-3.&&id.x<=2.&&uv.x>0.&&uv.x<1.&&uv.y>0.&&uv.y<1.){ vec2 at=vec2(id.x+3.,id.y); ink=texture(LEGEND,(at+vec2(uv.x,uv.y))/vec2(6.,4.)).r; }
      alb=mix(alb,id==vec2(0.)?vec3(.80):vec3(.30),ink); rough=mix(rough,.5,ink); sum+=k*ink*vec3(.93,.97,1.)*(id==vec2(0.)?.55+GLOW*2.:GLOW*.35); }
    // the fine grain of moulded plastic
    vec3 jit=vec3(rnd(),rnd(),rnd())-.5; n=normalize(n+jit*.035);
    float a=rough*rough; vec3 h=ggx(n,-d,a); float vh=max(dot(-d,h),0.); float F=f0+(1.-f0)*pow(1.-vh,5.);
    float ps=clamp(F*2.2+.12,.12,.9);
    if(rnd()<ps){ vec3 r=reflect(d,h); float nl=dot(n,r); if(nl<=0.) break; float nv=max(dot(n,-d),1e-3); k*=F*g1(nl,a)*g1(nv,a)*vh/(max(dot(n,h),1e-3)*nv)/ps; d=r; }
    else { k*=alb*(1.-F)/(1.-ps); d=cosine(n); }
    o=p+n*.003;
    float m=max(k.x,max(k.y,k.z)); if(b>0){ float s=min(1.,m*6.); if(rnd()>s) break; k/=s; }
  } sum=min(sum,vec3(12.)); return sum.x>=0.&&sum.y>=0.&&sum.z>=0.?sum:vec3(0); }

void main(){
  vec4 had=texelFetch(SUM,ivec2(gl_FragCoord.xy),0); if(had.a>=NEED){ O=had; return; }   // this point has all its samples
  S=uint(gl_FragCoord.x)*1973u+uint(gl_FragCoord.y)*9277u+uint(FRAME)*26699u|1u; for(int i=0;i<3;i++) rnd();
  vec3 w=normalize(AT-CAM),u=normalize(cross(w,vec3(0,1,0))),v=cross(u,w); vec3 sum=vec3(0);
  for(int i=0;i<N;i++){
    PRESS=mix(PRESS0,PRESS1,rnd());                                 // the shutter is open while the key moves
    vec2 f=(gl_FragCoord.xy+vec2(rnd()+rnd(),rnd()+rnd())-.5-R*.5)/R.y;
    vec3 d=normalize(w+(f.x*u+f.y*v)*FOV); vec3 at=CAM+d*(FOCUS/dot(d,w));
    float r=sqrt(rnd()),a=2.*PI*rnd(); vec3 o=CAM+(u*cos(a)+v*sin(a))*r*APERTURE; sum+=trace(o,normalize(at-o)); }
  O=had+vec4(sum,float(N)); }`;   // what the passes before have gathered, and this one
  function legends() {
    const c = document.createElement('canvas'), W = 512, H = 512; c.width = W * 6; c.height = H * 4; const g = c.getContext('2d');
    g.fillStyle = '#000'; g.fillRect(0, 0, c.width, c.height); g.fillStyle = '#fff'; g.textAlign = 'left'; g.textBaseline = 'alphabetic';
    const put = (col, row, s, size) => { g.font = `500 ${size}px "Segoe UI Variable Display", "Segoe UI"`; g.letterSpacing = '0px'; g.fillText(s, (col + 3) * W + 72, row * H + H - 84); };
    [['F9', -3], ['F10', -2], ['F11', -1], ['PrtSc', 0], ['Ins', 1], ['Del', 2]].forEach(([s, i]) => put(i, 0, s, i === 0 ? 142 : 128));
    [['9', -3], ['0', -2], ['\u2212', -1], ['=', 0]].forEach(([s, i]) => put(i, 1, s, 168));
    g.save(); g.translate((1 + 3) * W, H); g.scale(.45, 1); g.font = '500 128px "Segoe UI Variable Display"'; g.fillText('Backspace', 160, H - 84); g.restore();
    [['O', -3], ['P', -2], ['[', -1], [']', 0], ['\\', 1]].forEach(([s, i]) => put(i, 2, s, 168));
    [['K', -3], ['L', -2], [';', -1], ['\u2019', 0]].forEach(([s, i]) => put(i, 3, s, 168));
    return c;
  }
  return {
    make(canvas) {
      const card = document.createElement('canvas'), paper = canvas.getContext('2d'); card.width = canvas.width; card.height = canvas.height;
      const g = card.getContext('webgl2', { antialias: false, preserveDrawingBuffer: true, powerPreference: 'high-performance' });
      g.getExtension('EXT_color_buffer_float');
      const prog = fs => { const p = g.createProgram(); for (const [t, s] of [[g.VERTEX_SHADER, VS], [g.FRAGMENT_SHADER, fs]]) { const h = g.createShader(t); g.shaderSource(h, s); g.compileShader(h); if (!g.getShaderParameter(h, g.COMPILE_STATUS)) throw new Error(g.getShaderInfoLog(h)); g.attachShader(p, h); } g.linkProgram(p); if (!g.getProgramParameter(p, g.LINK_STATUS)) throw new Error(g.getProgramInfoLog(p)); return p; };
      const P = prog(FS), W = canvas.width, H = canvas.height;
      g.bindBuffer(g.ARRAY_BUFFER, g.createBuffer()); g.bufferData(g.ARRAY_BUFFER, new Float32Array([-1, -1, 3, -1, -1, 3]), g.STATIC_DRAW); g.enableVertexAttribArray(0); g.vertexAttribPointer(0, 2, g.FLOAT, false, 0, 0);
      // two pictures take turns: one is read, the other written. Nothing is added up in place
      const sums = [0, 1].map(() => { const x = g.createTexture(), f = g.createFramebuffer(); g.bindTexture(g.TEXTURE_2D, x); g.texStorage2D(g.TEXTURE_2D, 1, g.RGBA32F, W, H); for (const k of [g.TEXTURE_MIN_FILTER, g.TEXTURE_MAG_FILTER]) g.texParameteri(g.TEXTURE_2D, k, g.NEAREST);
        g.bindFramebuffer(g.FRAMEBUFFER, f); g.framebufferTexture2D(g.FRAMEBUFFER, g.COLOR_ATTACHMENT0, g.TEXTURE_2D, x, 0); return { x, f }; });
      const leg = g.createTexture(); g.activeTexture(g.TEXTURE1); g.bindTexture(g.TEXTURE_2D, leg); g.texImage2D(g.TEXTURE_2D, 0, g.R8, g.RED, g.UNSIGNED_BYTE, legends()); g.generateMipmap(g.TEXTURE_2D); g.texParameteri(g.TEXTURE_2D, g.TEXTURE_MIN_FILTER, g.LINEAR);
      g.activeTexture(g.TEXTURE0);
      const u = (p, n) => g.getUniformLocation(p, n);
      // waits for the card without touching the picture. Under load it still loses a piece now and then: build.py looks for that
      const done = async () => { const s = g.fenceSync(g.SYNC_GPU_COMMANDS_COMPLETE, 0); g.flush(); while (g.getSyncParameter(s, g.SYNC_STATUS) !== g.SIGNALED) await new Promise(k => setTimeout(k)); g.deleteSync(s); };
      return async (o = {}) => {
        const c = { cam: [-3.6, 6.2, 9.6], at: [-1.35, .3, .1], fov: .33, aperture: .20, focus: 0, press: [0, 0], glow: 1, light: 1, expose: 1.25, shift: [0, 0], spp: 64, seed: 1, ...o };
        const dist = Math.hypot(...[0, 1, 2].map(i => c.cam[i] - c.at[i])), w = c.at.map((v, i) => (v - c.cam[i]) / dist);
        const key = [0, .4, .1], focus = (c.focus || key.reduce((s, v, i) => s + (v - c.cam[i]) * w[i], 0)) + (c.rack || 0); // rack: how far from the key the lens is still looking
        g.useProgram(P); g.viewport(0, 0, W, H); g.clearColor(0, 0, 0, 0); g.uniform1i(u(P, 'SUM'), 0); g.activeTexture(g.TEXTURE0); let [from, to] = sums; g.bindFramebuffer(g.FRAMEBUFFER, from.f); g.clear(g.COLOR_BUFFER_BIT);
        g.uniform2f(u(P, 'R'), W, H); g.uniform3f(u(P, 'CAM'), ...c.cam); g.uniform3f(u(P, 'AT'), ...c.at); g.uniform1f(u(P, 'FOV'), c.fov); g.uniform1f(u(P, 'APERTURE'), c.aperture); g.uniform1f(u(P, 'FOCUS'), focus);
        g.uniform1f(u(P, 'PRESS0'), c.press[0]); g.uniform1f(u(P, 'PRESS1'), c.press[1]); g.uniform1f(u(P, 'GLOW'), c.glow); g.uniform1f(u(P, 'LIGHT'), c.light); g.uniform2f(u(P, 'SHIFT'), ...c.shift); g.uniform1i(u(P, 'LEGEND'), 1);
        // A busy card forgets pieces of the picture. Every point knows how many samples it has, so the passes go on until none is short of them.
        const n = 16, all = new Float32Array(W * H * 4); g.uniform1i(u(P, 'N'), n); g.uniform1f(u(P, 'NEED'), c.spp); let short = 1;
        for (let i = 0; short && i < 40 * c.spp / n; i++) {
          g.uniform1i(u(P, 'FRAME'), c.seed * 65536 + i); g.bindTexture(g.TEXTURE_2D, from.x); g.bindFramebuffer(g.FRAMEBUFFER, to.f); g.drawArrays(g.TRIANGLES, 0, 3); [from, to] = [to, from]; if (i % 4 === 3) await done();
          if (i + 1 >= c.spp / n && (i + 1 - c.spp / n) % 12 === 0) { await done(); g.bindFramebuffer(g.FRAMEBUFFER, from.f); g.readPixels(0, 0, W, H, g.RGBA, g.FLOAT, all); short = 0; for (let k = 3; k < all.length; k += 4) if (!(all[k] >= c.spp)) short++; }
        }
        if (short) throw new Error(`${short} points are short of samples`);
        // The picture is made here, from the numbers that were read back and counted: drawn on the card, it sometimes came with stale pieces from its cache.
        const pic = paper.createImageData(W, H), px = pic.data; let r = (c.seed * 7919) | 1; const grain = () => { r ^= r << 13; r ^= r >>> 17; r ^= r << 5; return r / 4294967296; };
        for (let y = 0, o = 0; y < H; y++) for (let x = 0, a = (H - 1 - y) * W * 4; x < W; x++, a += 4, o += 4) {
          const k = c.expose / all[a + 3], n = (grain() + grain()) * .008;                                          // a grain that hides the steps in dark gradients
          for (let q = 0; q < 3; q++) { const v = all[a + q] * k; px[o + q] = ((v * (2.51 * v + .03) / (v * (2.43 * v + .59) + .14)) ** (1 / 2.2) + n) * 255 + .5; }
          px[o + 3] = 255;
        }
        paper.putImageData(pic, 0, 0);
      };
    },
  };
})();
