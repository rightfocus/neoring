// «Сделать фото» показывает камеру компьютера, «ВебКамера» камеру телефона. Обе снимают фото и видео.
// Фото лежат в «Изображения\NeoRing», видео в «Видео\NeoRing». Картинка идёт, только пока окно видно.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace NeoRing
{
    class CameraWindow : PageWindow
    {
        // Своя страничка: она живёт внутри программы, картинка с камеры никуда не отправляется.
        const string Site = "https://camera.neoring.invalid/";
        static readonly string Html = Hue.Text(@"<!doctype html><meta charset=utf-8><style>html,body{margin:0;height:100%;background:#090D18;overflow:hidden}video,img,canvas{position:absolute;width:100%;height:100%;object-fit:contain}.m{transform:scaleX(-1)}
#n{position:absolute;inset:0;display:flex;align-items:center;justify-content:center;color:#fff;font:600 160px Bahnschrift,'Segoe UI';text-shadow:0 0 30px #22E6FF}#f{position:absolute;inset:0;background:#fff;opacity:0;pointer-events:none;transition:opacity .35s}img,canvas{display:none}</style>
<video id=v autoplay muted playsinline></video><canvas id=k></canvas><img id=p><div id=n></div><div id=f></div><script>
const v=document.getElementById('v'),p=document.getElementById('p'),n=document.getElementById('n'),f=document.getElementById('f');const k=document.getElementById('k');let stay=false,rec=null,rt=0,far=false,shown=false,s=null,mirror=true,turn=0,quad=0,tilt=0,last=null,pl=null;
function player(canvas, on) {
  // Показ H.264 Annex B с телефона: пакеты пачками, рисуем по времени кадра.
  const hasDecoder = typeof VideoDecoder === 'function';
  let stopped = false;
  let dead = false;
  let saw = false;
  let needKey = true;
  let haveLast = false;
  let lastTs = 0;
  let generation = 0;
  let dec = null;
  let codec = '';
  let cfgW = 0;
  let cfgH = 0;
  let mirror = false;
  let quad = 0;
  let tilt = 0;
  let shown = null;
  let shownRot = 0;
  let shownCount = 0;
  let lateCount = 0;
  let droppedCount = 0;
  let offset = 0;
  let haveOffset = false;
  let margin = 25;
  let marginTs = 0;
  let rafId = 0;
  let inError = false;
  const queue = [];
  const samples = [];
  const fpsQ = [];
  let meta = new Map();

  if (!hasDecoder) fail('нет VideoDecoder');
  else marginTs = now();

  function now() {
    return performance.now();
  }

  function fail(text) {
    if (dead) return;
    dead = true;
    if (on && typeof on.fail === 'function') on.fail(text);
  }

  function askKey() {
    if (!on || typeof on.key !== 'function') return;
    const t = now();
    if (t - askKey.at < 500) return;
    askKey.at = t;
    on.key();
  }
  askKey.at = -1000000;

  function hex2(n) {
    const s = '0123456789abcdef';
    return s[(n >> 4) & 15] + s[n & 15];
  }

  function readU16(u, o) {
    return (u[o] << 8) | u[o + 1];
  }

  function readU32(u, o) {
    return u[o] * 16777216 + (u[o + 1] << 16) + (u[o + 2] << 8) + u[o + 3];
  }

  // avc1. и три байта сразу после байта NAL типа 7 (SPS).
  function readCodec(u) {
    const n = u.length;
    let i = 0;
    while (i + 3 < n) {
      let off = 0;
      if (u[i] === 0 && u[i + 1] === 0 && u[i + 2] === 1) off = 3;
      else if (i + 4 < n && u[i] === 0 && u[i + 1] === 0 && u[i + 2] === 0 && u[i + 3] === 1) off = 4;
      if (!off) {
        i++;
        continue;
      }
      const nal = i + off;
      if (nal + 3 >= n) return null;
      if ((u[nal] & 31) === 7) {
        return 'avc1.' + hex2(u[nal + 1]) + hex2(u[nal + 2]) + hex2(u[nal + 3]);
      }
      i = nal + 1;
    }
    return null;
  }

  function closeFrame(frame) {
    if (!frame) return;
    try { frame.close(); } catch (e) {}
  }

  function hidden() {
    return typeof document !== 'undefined' && document.hidden;
  }

  function dropQueue() {
    while (queue.length) {
      closeFrame(queue.pop().frame);
      droppedCount++;
    }
  }

  function capQueue() {
    const cap = hidden() ? 1 : 20;
    while (queue.length > cap) {
      closeFrame(queue.shift().frame);
      droppedCount++;
    }
  }

  function rebuild() {
    generation++;
    const old = dec;
    dec = null;
    meta = new Map();
    if (old && old.state !== 'closed') {
      try { old.close(); } catch (e) {}
    }
    if (!hasDecoder || stopped || dead) return;
    const gen = generation;
    dec = new VideoDecoder({
      output: function (frame) { onFrame(frame, gen); },
      error: function () {
        if (gen !== generation || stopped || dead) return;
        onDecoderError();
      }
    });
  }

  function onDecoderError() {
    if (inError || stopped || dead) return;
    inError = true;
    rebuild();
    needKey = true;
    askKey();
    inError = false;
  }

  function probe(config, gen) {
    if (typeof VideoDecoder.isConfigSupported !== 'function') return;
    VideoDecoder.isConfigSupported(config).then(function (r) {
      if (gen !== generation || stopped || dead) return;
      if (!r || !r.supported) fail('настройка не поддержана');
    }, function () {
      if (gen !== generation || stopped || dead) return;
      fail('настройка не поддержана');
    });
  }

  // Annex B: description нет. Размер и codec — в configure.
  function setup(nextCodec, w, h) {
    if (!dec || dec.state === 'closed') rebuild();
    if (!dec) return false;
    const config = {
      codec: nextCodec,
      codedWidth: w,
      codedHeight: h,
      optimizeForLatency: true,
      hardwareAcceleration: 'no-preference'
    };
    try {
      dec.configure(config);
    } catch (e) {
      fail('настройка не поддержана');
      return false;
    }
    if (dec.state !== 'configured') {
      fail('настройка не поддержана');
      return false;
    }
    codec = nextCodec;
    cfgW = w;
    cfgH = h;
    needKey = false;
    probe(config, generation);
    return true;
  }

  function prune(t) {
    let i = 0;
    while (i < samples.length && t - samples[i].at > 5000) i++;
    if (i) samples.splice(0, i);
    if (!samples.length) return;
    let m = samples[0].delay;
    for (let k = 1; k < samples.length; k++) {
      if (samples[k].delay < m) m = samples[k].delay;
    }
    offset = m;
    haveOffset = true;
  }

  function percentile(t) {
    if (!haveOffset) return 25;
    const arr = [];
    for (let i = 0; i < samples.length; i++) {
      if (t - samples[i].at <= 3000) arr.push(samples[i].delay - offset);
    }
    if (!arr.length) return 25;
    arr.sort(function (a, b) { return a - b; });
    let idx = Math.ceil(arr.length * 0.95) - 1;
    if (idx < 0) idx = 0;
    if (idx >= arr.length) idx = arr.length - 1;
    let v = arr[idx];
    if (v < 25) v = 25;
    if (v > 180) v = 180;
    return v;
  }

  // Запас: 95-й перцентиль опозданий. Вверх сразу, вниз не быстрее 10 мс/с.
  function tune(t) {
    prune(t);
    const target = percentile(t);
    if (target > margin) margin = target;
    else if (target < margin) {
      const dt = t - marginTs;
      if (dt > 0) margin -= Math.min(margin - target, dt * 0.01);
    }
    if (margin < 25) margin = 25;
    if (margin > 180) margin = 180;
    marginTs = t;
  }

  function noteArrival(t, frameTime) {
    samples.push({ at: t, delay: t - frameTime });
    tune(t);
  }

  function resetTimeline() {
    samples.length = 0;
    haveOffset = false;
    offset = 0;
    margin = 25;
    marginTs = now();
    dropQueue();
    rebuild();
    needKey = true;
    haveLast = false;
  }

  function accept(bytes, key, ts, w, h, rot, arrival) {
    if (dead || stopped) return false;
    const parsed = key ? readCodec(bytes) : null;

    if (dec && dec.state === 'configured' && dec.decodeQueueSize > 12) {
      rebuild();
      needKey = true;
      askKey();
    }

    if (needKey && !key) {
      askKey();
      return false;
    }

    const want = parsed || codec;
    const cold = !dec || dec.state !== 'configured';
    const changed = (parsed && parsed !== codec) || w !== cfgW || h !== cfgH;
    if (cold || changed) {
      if (!key) {
        needKey = true;
        askKey();
        return false;
      }
      if (!want) {
        askKey();
        return false;
      }
      if (!dec || dec.state === 'closed') rebuild();
      if (dec && dec.state === 'configured') rebuild();
      if (!setup(want, w, h)) return false;
    }

    if (!dec || dec.state !== 'configured') {
      needKey = true;
      askKey();
      return false;
    }

    const us = ts * 1000;
    if (meta.size > 80) meta.delete(meta.keys().next().value);
    meta.set(us, { rot: rot, frameTime: ts });
    // Сдвиг считается по приходу, до того как декодер синхронно отдаст кадр.
    noteArrival(arrival, ts);
    const gen = generation;
    try {
      dec.decode(new EncodedVideoChunk({
        type: key ? 'key' : 'delta',
        timestamp: us,
        data: bytes
      }));
    } catch (e) {
      meta.delete(us);
      if (generation === gen) onDecoderError();
      return false;
    }
    return true;
  }

  function onFrame(frame, gen) {
    if (stopped || dead || gen !== generation) {
      if (!stopped) droppedCount++;
      closeFrame(frame);
      return;
    }
    const m = meta.get(frame.timestamp);
    if (m) meta.delete(frame.timestamp);
    const item = {
      frame: frame,
      frameTime: m ? m.frameTime : frame.timestamp / 1000,
      rot: m ? m.rot : 0
    };
    let i = queue.length;
    while (i > 0 && queue[i - 1].frameTime > item.frameTime) i--;
    queue.splice(i, 0, item);
    capQueue();
    // Скрытое окно не крутит rAF, поэтому подрезаем очередь здесь.
    if (hidden()) pump(now());
  }

  function show(item, t) {
    if (shown && shown !== item.frame) closeFrame(shown);
    shown = item.frame;
    shownRot = item.rot;
    draw();
    shownCount++;
    fpsQ.push(t);
    if (!saw) {
      saw = true;
      if (on && typeof on.first === 'function') on.first();
    }
    const due = item.frameTime + offset + margin;
    if (t - due > 20) lateCount++;
  }

  // Самый новый кадр, чьё время показа уже наступило. Более старые закрыть.
  function pump(t) {
    if (!queue.length || !haveOffset) return;
    let best = -1;
    for (let i = 0; i < queue.length; i++) {
      if (queue[i].frameTime + offset + margin <= t) best = i;
      else break;
    }
    if (best < 0) return;
    for (let i = 0; i < best; i++) {
      // Время уже вышло, но кадр обогнал более новый.
      closeFrame(queue[i].frame);
      lateCount++;
    }
    const item = queue[best];
    queue.splice(0, best + 1);
    show(item, t);
  }

  function loop(t) {
    if (stopped) return;
    rafId = requestAnimationFrame(loop);
    tune(t);
    pump(t);
    while (fpsQ.length && t - fpsQ[0] > 1000) fpsQ.shift();
  }

  // Сначала выпрямляем кадр, потом зеркало и наклон пользователя.
  function draw() {
    const f = shown;
    if (!f || !canvas) return;
    const w = f.displayWidth;
    const h = f.displayHeight;
    if (!w || !h) return;
    const fq = ((shownRot % 4) + 4) % 4;
    const odd = Math.abs(fq + quad) % 2;
    const W = odd ? h : w;
    const H = odd ? w : h;
    const ang = Math.abs(tilt) * Math.PI / 180;
    const z = Math.cos(ang) + Math.sin(ang) * Math.max(w / h, h / w);
    if (canvas.width !== W || canvas.height !== H) {
      canvas.width = W;
      canvas.height = H;
    }
    const g = canvas.getContext('2d');
    if (!g) return;
    g.setTransform(1, 0, 0, 1, W / 2, H / 2);
    g.rotate((quad * 90 + tilt) * Math.PI / 180);
    g.scale(mirror ? -z : z, z);
    g.rotate(fq * Math.PI / 2);
    g.drawImage(f, -w / 2, -h / 2);
  }

  function push(buffer) {
    if (stopped || dead || !hasDecoder || !buffer) return;
    const u = buffer instanceof ArrayBuffer ? new Uint8Array(buffer) : null;
    if (!u || u.length < 13 || u[0] !== 0x48) return;
    const key = (u[1] & 1) === 1;
    const rot = u[2] % 4;
    const ts = readU32(u, 4);
    const w = readU16(u, 8);
    const h = readU16(u, 10);
    if (!w || !h) return;
    if (haveLast) {
      const gap = ts - lastTs;
      if (gap < 0 || gap > 2000) resetTimeline();
    }
    // Копия: вызывающий может переиспользовать ArrayBuffer.
    if (accept(u.slice(12), key, ts, w, h, rot, now())) {
      lastTs = ts;
      haveLast = true;
    }
  }

  function look(o) {
    if (o) {
      if (typeof o.mirror !== 'undefined') mirror = !!o.mirror;
      if (typeof o.quad !== 'undefined') {
        quad = +o.quad;
        if (quad !== quad) quad = 0;
      }
      if (typeof o.tilt !== 'undefined') {
        tilt = +o.tilt;
        if (tilt !== tilt) tilt = 0;
      }
    }
    if (shown) draw();
  }

  function onHide() {
    if (!hidden()) return;
    while (queue.length > 1) {
      closeFrame(queue.shift().frame);
      droppedCount++;
    }
  }

  function stop() {
    if (stopped) return;
    stopped = true;
    if (rafId) cancelAnimationFrame(rafId);
    rafId = 0;
    if (typeof document !== 'undefined' && document.removeEventListener) {
      document.removeEventListener('visibilitychange', onHide);
    }
    generation++;
    while (queue.length) closeFrame(queue.pop().frame);
    closeFrame(shown);
    shown = null;
    meta = new Map();
    if (dec && dec.state !== 'closed') {
      try { dec.close(); } catch (e) {}
    }
    dec = null;
  }

  function stats() {
    const t = now();
    while (fpsQ.length && t - fpsQ[0] > 1000) fpsQ.shift();
    return {
      shown: shownCount,
      late: lateCount,
      dropped: droppedCount,
      buffer: Math.round(margin),
      fps: fpsQ.length
    };
  }

  if (hasDecoder && typeof document !== 'undefined' && document.addEventListener) {
    document.addEventListener('visibilitychange', onHide);
  }

  if (hasDecoder) rafId = requestAnimationFrame(loop);

  return {
    push: push,
    look: look,
    stop: stop,
    stats: stats
  };
}
const say=o=>chrome.webview.postMessage(o);
// Запись идёт с отдельного холста: размер кадра и зеркало в файле не прыгают, даже если телефон повернули.
function cut(){if(!rec)return;const r=rec;rec=null;clearInterval(rt);if(r.state!=='inactive')r.stop()}
async function film(sound){const my=turn,x=far?k:v,w=far?k.width:v.videoWidth,h=far?k.height:v.videoHeight;if(rec||(far?!shown:!s)||w<16){say({type:'norec'});return}let mic=null;
if(sound)try{mic=await navigator.mediaDevices.getUserMedia({audio:true})}catch(e){say({type:'mute'})}
const free=()=>{if(mic)mic.getTracks().forEach(t=>t.stop())};if(my!==turn){free();say({type:'norec'});return}
try{const c=document.createElement('canvas'),z=Math.min(1,1920/Math.max(w,h));c.width=Math.round(w*z/2)*2;c.height=Math.round(h*z/2)*2;const g=c.getContext('2d'),draw=()=>{const a=far?k.width:v.videoWidth,b=far?k.height:v.videoHeight;if(a<16)return;const q=Math.min(c.width/a,c.height/b),mi=mirror&&!far;g.setTransform(1,0,0,1,0,0);g.fillStyle='#000';g.fillRect(0,0,c.width,c.height);g.setTransform(mi?-1:1,0,0,1,mi?c.width:0,0);g.drawImage(x,(c.width-a*q)/2,(c.height-b*q)/2,a*q,b*q)};draw();
const st=c.captureStream(30);if(mic)mic.getAudioTracks().forEach(t=>st.addTrack(t));const kinds=mic?['video/mp4;codecs=avc1.640028,mp4a.40.2','video/mp4;codecs=avc1.42E028,mp4a.40.2','video/webm;codecs=vp8,opus']:['video/mp4;codecs=avc1.640028','video/mp4;codecs=avc1.42E028','video/webm;codecs=vp8'];const m=new MediaRecorder(st,{mimeType:kinds.find(i=>MediaRecorder.isTypeSupported(i)),videoBitsPerSecond:8000000});let q=Promise.resolve();
m.ondataavailable=e=>{if(e.data.size)q=q.then(()=>new Promise(ok=>{const f=new FileReader();f.onloadend=()=>{if(f.result)say({type:'part',data:f.result});ok()};f.readAsDataURL(e.data)}))};
m.onstop=()=>{if(rec===m){rec=null;clearInterval(rt)}free();st.getTracks().forEach(t=>t.stop());q=q.then(()=>say({type:'end'}))};m.onerror=()=>{if(m.state!=='inactive')m.stop()};
rec=m;rt=setInterval(draw,33);m.start(1000);say({type:'rec',ext:m.mimeType.includes('mp4')?'mp4':'webm'})}catch(e){free();clearInterval(rt);rec=null;say({type:'norec'})}}
function stop(){cut();turn++;if(pl){pl.stop();pl=null}shown=false;last=null;n.textContent='';if(s)s.getTracks().forEach(t=>t.stop());s=null;v.srcObject=null}
// Кадр с телефона ложится на холст уже повёрнутым и отражённым: фото и видео берутся с него же.
function lay(){if(pl){pl.look({mirror,quad,tilt});return}const i=last;if(!far||!i)return;const w=i.naturalWidth,h=i.naturalHeight,o=quad%2,W=o?h:w,H=o?w:h,t=Math.abs(tilt)*Math.PI/180,z=Math.cos(t)+Math.sin(t)*Math.max(w/h,h/w);if(k.width!==W||k.height!==H){k.width=W;k.height=H}const g=k.getContext('2d');g.setTransform(1,0,0,1,W/2,H/2);g.rotate((quad*90+tilt)*Math.PI/180);g.scale(mirror?-z:z,z);g.drawImage(i,-w/2,-h/2)}
function bend(a,b){quad=a;tilt=b;lay()}
function phone(){stop();far=true;p.style.display=v.style.display='none';k.width=k.height=1;k.style.display='block'}
// Видео H.264 играет ровно по времени кадров, JPEG со старых телефонов показывается сразу.
function flow(d){if(!far)return;if(!pl){last=null;pl=player(k,{first:()=>{shown=true;say({type:'far'})},key:()=>say({type:'key'}),fail:()=>say({type:'jpeg'})});pl.look({mirror,quad,tilt})}const b=atob(d),u=new Uint8Array(b.length);for(let i=0;i<b.length;i++)u[i]=b.charCodeAt(i);pl.push(u.buffer)}
chrome.webview.addEventListener('message',e=>{if(e.data[0]!=='/'){flow(e.data);return}if(pl){pl.stop();pl=null}const my=turn,i=new Image();i.onload=()=>{if(far&&my===turn){last=i;lay();if(!shown){shown=true;say({type:'far'})}}say({type:'next'})};i.onerror=()=>say({type:'next'});i.src='data:image/jpeg;base64,'+e.data});
async function start(id){stop();far=false;k.style.display='none';v.style.display='block';p.style.display='none';const my=turn;try{const want={audio:false,video:{deviceId:id?{exact:id}:undefined,width:{ideal:1920},height:{ideal:1080}}};let q;try{q=await navigator.mediaDevices.getUserMedia(want)}catch(e){if(e.name!=='NotReadableError'&&e.name!=='AbortError')throw e;await new Promise(r=>setTimeout(r,700));if(my!==turn)return;q=await navigator.mediaDevices.getUserMedia(want)}

if(my!==turn){q.getTracks().forEach(t=>t.stop());return}s=q;v.srcObject=q;v.play().catch(()=>{});q.getVideoTracks()[0].onended=()=>{if(my===turn)say({type:'error',name:'Ended'})};
const l=(await navigator.mediaDevices.enumerateDevices()).filter(d=>d.kind==='videoinput').map(d=>({id:d.deviceId,name:d.label}));say({type:'on',id:q.getVideoTracks()[0].getSettings().deviceId,list:l})}catch(e){if(my===turn)say({type:'error',name:e.name})}}
function look(m){mirror=m;v.className=m?'m':'';lay()}look(true);
async function shoot(wait){const my=turn;for(let i=wait;i>0;i--){n.textContent=i;await new Promise(r=>setTimeout(r,1000));if(my!==turn)return}n.textContent='';for(let i=0;!far&&i<50&&v.videoWidth<16;i++){await new Promise(r=>setTimeout(r,100));if(my!==turn)return}const src=far?k:v,w=far?k.width:v.videoWidth,h=far?k.height:v.videoHeight;if(far?!shown:!s||w<16){say({type:'error',name:'NotReadableError'});return}
const c=document.createElement('canvas');c.width=w;c.height=h;const g=c.getContext('2d');if(mirror&&!far){g.translate(c.width,0);g.scale(-1,1)}g.drawImage(src,0,0);const d=c.toDataURL('image/jpeg',.95);f.style.opacity=.9;setTimeout(()=>f.style.opacity=0,40);if(!stay){p.src=d;p.style.display='block'}say({type:'photo',data:d})}
say({type:'ready'})</script>");

        readonly ComboBox cams = new ComboBox { Width = 250, Height = 36, ToolTip = "Какая камера" };
        readonly CheckBox voice = new CheckBox { Content = "Звук", IsChecked = true, ToolTip = "Записывать в видео звук с микрофона компьютера", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        readonly CheckBox delay = new CheckBox { Content = "Через 3 секунды", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) }, mirror = new CheckBox { Content = "Как в зеркале", IsChecked = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        readonly Button shoot = new Button { Content = "Фото", Height = 44, MinWidth = 110, FontSize = 17, Padding = new Thickness(20, 0, 20, 0), Foreground = Brushes.White, Background = new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)), BorderBrush = new SolidColorBrush(Hue.Rgb(0xFF, 0x3D, 0xA8)), IsEnabled = false };
        readonly Button film = new Button { Content = "● Видео", Height = 44, MinWidth = 120, FontSize = 17, Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(20, 0, 20, 0), Foreground = Brushes.White, IsEnabled = false };
        readonly Button open = After("Открыть"), copy = After("Скопировать"), memory = After("В память"), folder = After("Папка");
        readonly TextBlock status = Plate(new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left });
        bool ready, on, filling, showing; string want, file; Lean lean; readonly bool phone; // phone: камера телефона
        FileStream tape; string tapeName; DateTime since; bool leaving, asked; readonly DispatcherTimer clock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        static Button After(string s) { return new Button { Content = s, Height = 36, Margin = new Thickness(8, 0, 0, 0), IsEnabled = false }; }
        public static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "NeoRing"); } }
        public static string Films { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "NeoRing"); } }

        protected override string PinTip { get { return "Закрепить: окно останется на экране, а запись продолжится, даже когда NeoRing закроется"; } }
        public CameraWindow(bool phone = false) : base(phone ? "ВебКамера" : "Сделать фото")
        {
            this.phone = phone; Width = 880; Height = 650; MinWidth = 440; MinHeight = 420; hint.Text = "Включаю камеру…"; Closed += delegate { Unlink(); Seal(); }; if (phone) { want = "F"; cams.Items.Add(new ComboBoxItem { Content = "Передняя камера телефона", Tag = "F" }); cams.Items.Add(new ComboBoxItem { Content = "Основная камера телефона", Tag = "B" }); cams.SelectedIndex = 0; } folder.IsEnabled = true;
            System.Windows.Automation.AutomationProperties.SetName(cams, "Камера");
            var top = new WrapPanel(); foreach (FrameworkElement e in new FrameworkElement[] { cams, mirror, delay, voice }) { e.Margin = new Thickness(e.Margin.Left, 0, 0, 6); top.Children.Add(e); }
            if (phone) { lean = new Lean(want) { Margin = new Thickness(0, 0, 0, 6) }; lean.Changed = Bend; top.Children.Add(lean); Closed += delegate { Lean.Keep(); }; }
            if (!phone) { var far = new Button { Content = "ВебКамера", Height = 36, Margin = new Thickness(12, 0, 0, 6), ToolTip = "Камера телефона вместо камеры компьютера" }; far.Click += delegate { Close(); App.ShowWebcam(); }; top.Children.Add(far); }
            var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) }; foreach (Button b in new[] { shoot, film, open, copy, memory, folder }) { b.Margin = new Thickness(0, 0, 8, 6); row.Children.Add(b); }
            var p = new DockPanel(); foreach (UIElement e in new UIElement[] { top }) { DockPanel.SetDock(e, Dock.Top); p.Children.Add(e); }
            foreach (UIElement e in new UIElement[] { status, row }) { DockPanel.SetDock(e, Dock.Bottom); p.Children.Add(e); } p.Children.Add(place); Body = p;

            shoot.Click += delegate { if (showing) { Again(); return; } if (!on) return; shoot.IsEnabled = false; status.Text = delay.IsChecked == true ? "Приготовьтесь…" : ""; Js("shoot(" + (delay.IsChecked == true ? 3 : 0) + ")"); };
            mirror.Click += delegate { Js("look(" + (mirror.IsChecked == true ? "true" : "false") + ")"); };
            cams.SelectionChanged += delegate { var i = cams.SelectedItem as ComboBoxItem; if (filling || i == null) return; want = (string)i.Tag; if (phone) { mirror.IsChecked = want == "F"; lean.Use(want); } Again(); };
            film.Click += delegate { if (tape != null) { film.IsEnabled = false; Js("cut()"); return; } if (!on) return; asked = true; film.IsEnabled = false; Js("film(" + (voice.IsChecked == true ? "true" : "false") + ")"); };
            clock.Tick += delegate { status.Text = "● Идёт запись " + (DateTime.Now - since).ToString(@"m\:ss") + (voice.IsEnabled ? "" : ", без звука"); };
            // Закрывают посреди записи: сначала дописать видео, потом закрыться.
            Closing += delegate(object s, System.ComponentModel.CancelEventArgs e) { if (tape == null || leaving || view == null) return; e.Cancel = true; leaving = true; film.IsEnabled = false; Js("stop()"); var late = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) }; late.Tick += delegate { late.Stop(); if (!closed) Close(); }; late.Start(); };
            open.Click += delegate { Try(delegate { Actions.Start(file, ""); }); };
            folder.Click += delegate { Try(delegate { string d = file != null ? Path.GetDirectoryName(file) : Dir; Directory.CreateDirectory(d); Actions.Start(d, ""); }); };
            memory.Click += delegate { Try(delegate { MemoryStore.AddPhoto(file); memory.IsEnabled = false; status.Text = "Фото в общей памяти"; }); };
            copy.Click += delegate { Try(delegate { var d = new DataObject(); d.SetImage(System.Windows.Media.Imaging.BitmapFrame.Create(new MemoryStream(File.ReadAllBytes(file)), System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad)); d.SetFileDropList(new System.Collections.Specialized.StringCollection { file }); Clipboard.SetDataObject(d, true); status.Text = "Фото скопировано"; }); };
            // Окно спрятали: камера выключается и её огонёк гаснет.
            Action turn = delegate { if (closed) return; if (WindowState == WindowState.Minimized || !IsVisible) Off(); else if (!showing && !leaving && ready && !linked) Again(); }; StateChanged += delegate { turn(); }; IsVisibleChanged += delegate { turn(); }; // спрятанное окно не снимает
            Loaded += delegate { Begin(); };
        }
        void Try(Action a) { try { a(); } catch (COMException) { status.Text = "Буфер обмена занят, попробуйте ещё раз"; } catch (Exception ex) { status.Text = "Не получилось: " + ex.Message; } }
        void Bend() { Js("bend(" + lean.Quad + "," + lean.Tilt.ToString(CultureInfo.InvariantCulture) + ")"); }
        void Js(string s) { if (view != null && ready) { var t = view.CoreWebView2.ExecuteScriptAsync(s); } }
        // Кадры с телефона отдаёт NeoRingLink на этом же компьютере: длина, затем JPEG. Длина 0 значит, что камера на телефоне выключена.
        // «ВебКамера» подключается к каналу Webcam: подключились — телефон включает камеру, отключились — выключает. Байт F или B выбирает камеру, отрицательная длина это состояние.
        // Прежние версии NeoRingLink знают только Channel, там камеру включают на самом телефоне.
        static string Webcam = "NeoRing.PhoneWebcam", Channel = "NeoRing.PhoneCamera"; volatile int link; NamedPipeClientStream pipe; byte[] frame; bool sending, linked; int passed;
        static string State(int n)
        {
            return n == -1 ? "Телефон не на связи. Откройте на нём NeoRing и проверьте, что он в той же сети Wi-Fi" : n == -2 ? "Телефон получил просьбу. Если на нём появилось уведомление, нажмите его, и камера включится"
                : n == -3 ? "Телефон не дал включить камеру. Разрешите NeoRing доступ к камере на телефоне" : n == -4 ? "Камера телефона занята или не включилась. Закройте на телефоне другие программы с камерой" : n == -5 ? "Приложение на телефоне старое и не умеет включать камеру с компьютера. Обновите его" : "Камера телефона пока не готова";
        }
        void Tell(char c) { var p = pipe; if (p == null || !p.CanWrite) return; try { p.WriteByte((byte)c); p.Flush(); } catch (IOException) { } catch (ObjectDisposedException) { } catch (InvalidOperationException) { } }
        void Unlink() { link++; frame = null; sending = linked = false; var p = pipe; pipe = null; if (p != null) p.Dispose(); }
        void Link()
        {
            Unlink(); linked = true; int my = link; string side = want; status.Text = "Включаю камеру на телефоне…";
            var t = new Thread(delegate()
            {
                while (my == link)
                {
                    try
                    {
                        bool old = false; NamedPipeClientStream one = null;
                        try { one = new NamedPipeClientStream(".", Webcam, PipeDirection.InOut, PipeOptions.Asynchronous); one.Connect(400); }
                        catch (TimeoutException) { one.Dispose(); if (my != link) return; old = true; one = new NamedPipeClientStream(".", Channel, PipeDirection.In, PipeOptions.Asynchronous); }
                        using (var p = one)
                        {
                            if (old) p.Connect(600); Dispatcher.Invoke(new Action(delegate { if (my == link) pipe = p; })); if (my != link) return;
                            if (!old) { p.WriteByte((byte)side[0]); p.Flush(); }
                            var r = new BinaryReader(p);
                            while (my == link)
                            {
                                int n = r.ReadInt32(); if (!old && n < 0) { Dispatcher.Invoke(new Action(delegate { if (my == link) Blank(State(n)); })); continue; } if (n < 0 || n > 8 << 20) throw new IOException(); byte[] b = r.ReadBytes(n); if (b.Length < n) throw new IOException();
                                Dispatcher.Invoke(new Action(delegate { if (my == link) Frame(b); }));
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        if (my != link) return; if (!(ex is IOException || ex is TimeoutException || ex is ObjectDisposedException || ex is InvalidOperationException || ex is UnauthorizedAccessException)) throw;
                        Dispatcher.BeginInvoke(new Action(delegate { if (my == link) Blank("Нет связи с телефоном. Проверьте её в меню NeoRing, пункт «Телефон»"); })); Thread.Sleep(1000);
                    }
                }
            }) { IsBackground = true, Name = "Камера телефона" };
            t.Start();
        }
        void Blank(string why) { if (on) Js("phone()"); on = shoot.IsEnabled = false; if (tape == null) film.IsEnabled = false; frame = null; status.Text = why; }
        void Frame(byte[] b)
        {
            if (b.Length > 12 && b[0] == 0x48) { frame = null; sending = false; if (view != null) view.CoreWebView2.PostWebMessageAsString(Convert.ToBase64String(b)); return; } // H.264: нужен каждый кадр по порядку
            if (b.Length < 3 || b[0] != 0xFF || b[1] != 0xD8) { Blank("Включите камеру на телефоне: NeoRing, «Камера для компьютера», «Включить камеру»"); return; }
            frame = b; if (!sending || unchecked(Environment.TickCount - passed) > 700) Pass(); // страничка могла потерять кадр, пока открывалась: не ждём её ответа вечно
        }
        // Следующий кадр уходит, когда показан прежний: отставать картинка не будет.
        void Pass() { byte[] b = frame; frame = null; sending = b != null && view != null; passed = Environment.TickCount; if (sending) view.CoreWebView2.PostWebMessageAsString(Convert.ToBase64String(b)); }
        void Off() { Unlink(); on = false; shoot.IsEnabled = showing; film.IsEnabled = false; Js("stop()"); }
        void Again()
        {
            Unlink();
            showing = on = false; shoot.Content = "Фото"; shoot.IsEnabled = film.IsEnabled = false; status.Text = "Включаю камеру…"; if (!phone) open.IsEnabled = copy.IsEnabled = memory.IsEnabled = false;
            if (phone) { Bend(); Js("stay=true;look(" + (mirror.IsChecked == true ? "true" : "false") + ");phone()"); Link(); return; }
            Js("look(" + (mirror.IsChecked == true ? "true" : "false") + ");start(" + new JavaScriptSerializer().Serialize(want) + ")");
        }
        async void Begin()
        {
            try { await Start(); if (closed) return; view.CoreWebView2.Navigate(Site); Reveal(); }
            catch (Exception ex) { if (!closed) Say(ex is WebView2RuntimeNotFoundException ? "Для камеры нужен компонент Microsoft Edge WebView2. На этом компьютере его нет." : "Камера не включилась: " + ex.Message); }
        }
        protected override void Setup(CoreWebView2Environment env, CoreWebView2 c)
        {
            c.Settings.AreDefaultContextMenusEnabled = c.Settings.AreDevToolsEnabled = c.Settings.IsZoomControlEnabled = c.Settings.IsStatusBarEnabled = false;
            c.AddWebResourceRequestedFilter(Site + "*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
            c.WebResourceRequested += delegate(object s, CoreWebView2WebResourceRequestedEventArgs e) { e.Response = env.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(Html)), 200, "OK", "Content-Type: text/html; charset=utf-8"); };
            c.NavigationStarting += delegate(object s, CoreWebView2NavigationStartingEventArgs e) { if (e.Uri != Site) e.Cancel = true; };
            c.NewWindowRequested += delegate(object s, CoreWebView2NewWindowRequestedEventArgs e) { e.Handled = true; };
            c.PermissionRequested += delegate(object s, CoreWebView2PermissionRequestedEventArgs e) { e.SavesInProfile = false; e.State = e.Uri == Site && (e.PermissionKind == CoreWebView2PermissionKind.Camera && !phone || e.PermissionKind == CoreWebView2PermissionKind.Microphone && asked) ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny; };
            c.WebMessageReceived += delegate(object s, CoreWebView2WebMessageReceivedEventArgs e) { if (e.Source == Site) Got(new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(e.WebMessageAsJson)); };
        }
        void Got(Dictionary<string, object> m)
        {
            switch ((string)m["type"])
            {
                case "ready": ready = true; if (WindowState != WindowState.Minimized && IsVisible) Again(); break;
                case "next": Pass(); break;
                case "key": Tell('K'); break;
                case "jpeg": Tell('J'); break; // видео не раскодировать: пусть телефон шлёт картинки
                case "far": if (pipe != null) { on = shoot.IsEnabled = film.IsEnabled = true; status.Text = "Камера телефона включена. Картинку видите только вы"; } break;
                case "on":
                    if (phone) break;
                    on = shoot.IsEnabled = film.IsEnabled = true; status.Text = "Камера включена. Картинку видите только вы"; filling = true; cams.Items.Clear(); want = m["id"] as string;
                    foreach (Dictionary<string, object> d in ((System.Collections.IEnumerable)m["list"]).Cast<Dictionary<string, object>>())
                    {
                        string n = System.Text.RegularExpressions.Regex.Replace((string)d["name"], @"\s*\([0-9a-f]{4}:[0-9a-f]{4}\)$", ""); var i = new ComboBoxItem { Content = n.Length > 0 ? n : "Камера", Tag = d["id"] }; cams.Items.Add(i);
                        if ((string)d["id"] == want) cams.SelectedItem = i;
                    }
                    filling = false; break;
                case "photo": Keep((string)m["data"]); break;
                case "mute": voice.IsEnabled = false; break;
                case "norec": asked = false; voice.IsEnabled = true; film.IsEnabled = on; if (on) status.Text = "Запись не началась, попробуйте ещё раз"; break;
                case "rec": Film((string)m["ext"]); break;
                case "part": if (tape != null) try { byte[] b = Bytes((string)m["data"]); tape.Write(b, 0, b.Length); } catch (IOException ex) { Js("cut()"); App.Notify("Видео больше не пишется", ex.Message); } break;
                case "end": Seal(); if (leaving) Close(); break;
                case "error":
                    if (phone) { shoot.IsEnabled = on; break; } on = false; film.IsEnabled = false; string w = (string)m["name"]; bool allow = w == "NotAllowedError"; status.Text = allow ? "Windows не даёт камеру. Включите её: Параметры, Конфиденциальность, Камера" : w == "NotFoundError" ? "Камера не найдена" : w == "NotReadableError" ? "Камера занята другой программой. Закройте её и нажмите «Включить снова»" : w == "OverconstrainedError" ? "Этой камеры больше нет, выберите другую" : "Камера отключилась";
                    if (w == "OverconstrainedError") want = null; showing = true; shoot.Content = "Включить снова"; shoot.IsEnabled = true; break;
            }
        }
        static byte[] Bytes(string data) { return Convert.FromBase64String(data.Substring(data.LastIndexOf(',') + 1)); }
        void Film(string ext)
        {
            try
            {
                Directory.CreateDirectory(Films); string n = Path.Combine(Films, "Видео " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss")); tapeName = n + "." + ext; for (int i = 2; File.Exists(tapeName); i++) tapeName = n + " (" + i + ")." + ext;
                tape = new FileStream(tapeName, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            }
            catch (Exception ex) { asked = false; tape = null; Js("cut()"); status.Text = "Видео не записывается: " + ex.Message; return; }
            since = DateTime.Now; film.Content = "■ Стоп"; film.IsEnabled = true; cams.IsEnabled = false; clock.Start();
        }
        // Запись кончилась: сама, кнопкой, из-за связи или потому, что окно спрятали.
        void Seal()
        {
            clock.Stop(); asked = false; film.Content = "● Видео"; film.IsEnabled = on; cams.IsEnabled = voice.IsEnabled = true; if (tape == null) return;
            long size = tape.Length; tape.Dispose(); tape = null; if (size == 0) { File.Delete(tapeName); status.Text = "Видео получилось пустым"; return; }
            file = tapeName; open.IsEnabled = true; copy.IsEnabled = memory.IsEnabled = false; status.Text = "Видео сохранено: Видео\\NeoRing\\" + Path.GetFileName(file);
            if (closed || !IsVisible) App.Notify("Видео сохранено", Path.GetFileName(file));
        }
        void Keep(string data)
        {
            // Камера телефона и запись видео после снимка продолжают работать.
            if (phone || tape != null) shoot.IsEnabled = on; else { showing = true; shoot.Content = "Ещё раз"; shoot.IsEnabled = true; on = film.IsEnabled = false; Js("stop()"); }
            Try(delegate
            {
                byte[] b = Bytes(data); Directory.CreateDirectory(Dir);
                string n = Path.Combine(Dir, "Фото " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss")); file = n + ".jpg"; for (int i = 2; File.Exists(file); i++) file = n + " (" + i + ").jpg";
                File.WriteAllBytes(file, b); open.IsEnabled = copy.IsEnabled = memory.IsEnabled = true; status.Text = "Сохранено: Изображения\\NeoRing\\" + Path.GetFileName(file);
            });
        }
    }
}
