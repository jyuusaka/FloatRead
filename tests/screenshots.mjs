// Node 22+, Edge in a disposable headless profile. Only the detached WPF output is displayed.
import { spawn } from 'node:child_process';
import { mkdtemp, readFile, mkdir, writeFile, rm } from 'node:fs/promises';
import { once } from 'node:events';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { setTimeout as wait } from 'node:timers/promises';

const profile = await mkdtemp(join(tmpdir(), 'FloatRead-CDP-'));
const edge = process.env.EDGE_PATH ?? 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe';
const child = spawn(edge, ['--headless=new', '--disable-gpu', '--no-first-run', '--no-default-browser-check',
  '--disable-background-networking', '--remote-debugging-port=0', '--user-data-dir=' + profile, 'about:blank'],
  { windowsHide: true, stdio: 'ignore' });
const exited = once(child, 'exit');
let ws;
try {
  let port;
  for (let i = 0; i < 150 && !port; i++) {
    await wait(100);
    const state = await readFile(join(profile, 'DevToolsActivePort'), 'utf8').catch(() => '');
    port = state.split('\n')[0].trim();
  }
  if (!port) throw Error('Headless renderer did not start');
  const pages = await (await fetch('http://127.0.0.1:' + port + '/json/list')).json();
  ws = new WebSocket(pages.find(x => x.type === 'page' && x.url === 'about:blank').webSocketDebuggerUrl);
  await once(ws, 'open');
  let id = 0;
  async function send(method, params = {}) {
    ws.send(JSON.stringify({ id: ++id, method, params }));
    for (;;) {
      const [event] = await once(ws, 'message', {signal: AbortSignal.timeout(15000)});
      const msg = JSON.parse(event.data);
      if (msg.id !== id) continue;
      if (msg.error || msg.result?.exceptionDetails) throw Error(JSON.stringify(msg));
      return msg.result;
    }
  }

  const destination = process.argv[2] ?? 'docs/images';
  await mkdir(destination, {recursive: true});
  const names = ['reader', 'text', 'settings'];
  if (process.argv[2]) names.push('welcome', 'idle', 'type', 'keys', 'light', 'light-settings', 'compact', 'chapters',
    'wheel-16', 'wheel-80', 'wheel-160', 'cloud');
  for (const name of names) {
    const png = await readFile('artifacts/render/' + name + '.png');
    const width = png.readUInt32BE(16), height = png.readUInt32BE(20);
    await send('Emulation.setDeviceMetricsOverride', {width, height, deviceScaleFactor: 1, mobile: false});
    const background = name.startsWith('light') ? '#E5E5E7' : name === 'text' ? '#111113' : '#0F1012';
    const src = 'data:image/png;base64,' + png.toString('base64');
    await send('Runtime.evaluate', {awaitPromise: true, expression:
      `(async () => {
        document.body.style.cssText = 'margin:0;background:${background}';
        const image = new Image();
        image.src = '${src}';
        await image.decode();
        document.body.replaceChildren(image);
        await new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)));
      })()`});
    const shot = await send('Page.captureScreenshot', {format: 'png', fromSurface: true});
    await writeFile(join(destination, name + '.png'), Buffer.from(shot.data, 'base64'));
    console.log(name, width, height);
  }
  await send('Browser.close');
} finally {
  ws?.close();
  if (child.exitCode === null) await Promise.race([exited, wait(3000)]);
  if (child.exitCode === null) child.kill();
  await exited;
  await rm(profile, {recursive: true, force: true, maxRetries: 5, retryDelay: 400});
}
