// Source: Dev harness for T-105 (moved into the repo by QA in T-112). Usage: node portal-timer.check.js <portal.js>
// Loads portal.js with fake DOM, clock, timers and localStorage to check touch throttle + idle sign-out.
const fs = require('fs'); const vm = require('vm');
function run(scenario) {
  let now = 1_000_000; const timers = []; const posts = []; const listeners = {}; const store = {};
  let reloads = 0;
  const el = (attrs) => ({ getAttribute: k => attrs[k] ?? null, addEventListener() {}, querySelectorAll: () => [], classList: { toggle() {}, add() {}, remove() {} } });
  const root = el({ 'data-signed-in': 'true', 'data-idle-seconds': '600' });
  const ctx = {
    Date: { now: () => now },
    setTimeout: (fn, ms) => { const t = { at: now + ms, fn, done: false }; timers.push(t); return t; },
    clearTimeout: t => { if (t) t.done = true; },
    setInterval: (fn, ms) => { const tick = () => { fn(); timers.push({ at: now + ms, fn: tick, done: false }); }; timers.push({ at: now + ms, fn: tick, done: false }); },
    parseInt, isNaN, String, Math, Array, Object, URLSearchParams,
    HubApi: { post: (path) => { posts.push({ path, at: now }); return Promise.resolve({ status: 204 }); } },
    document: {
      getElementById: id => id === 'pt-root' ? root : null,
      addEventListener: (n, f) => (listeners[n] = listeners[n] || []).push(f), hidden: false,
    },
    window: { localStorage: { getItem: k => store[k] ?? null, setItem: (k, v) => { store[k] = v; } },
      addEventListener: (n, f) => (listeners[n] = listeners[n] || []).push(f), location: { reload: () => reloads++ } },
  };
  vm.createContext(ctx); vm.runInContext(fs.readFileSync(process.argv[2], 'utf8'), ctx);
  const advance = ms => { const end = now + ms; for (;;) { const due = timers.filter(t => !t.done && t.at <= end).sort((a, b) => a.at - b.at)[0]; if (!due) break; now = due.at; due.done = true; due.fn(); } now = end; };
  const act = () => (listeners.pointerdown || []).forEach(f => f());
  return scenario({ act, advance, posts, store, reloads: () => reloads, now: () => now, start: 1_000_000 });
}
const S = 1000, M = 60 * S; let failed = 0;
const check = (name, cond) => { console.log((cond ? 'ok   ' : 'FAIL ') + name); if (!cond) failed++; };

run(t => { // leading + trailing
  t.advance(70 * S); t.act();                 // >1 min after load: leading touch now
  check('leading touch sent immediately', t.posts.filter(p => p.path === 'touch').length === 1);
  t.advance(10 * S); t.act();                 // inside 1 min: schedule trailing
  t.advance(10 * S); t.act();
  check('no extra touch inside the minute', t.posts.filter(p => p.path === 'touch').length === 1);
  t.advance(60 * S);
  const touches = t.posts.filter(p => p.path === 'touch');
  check('one trailing touch at lastTouch + 1 min', touches.length === 2 && touches[1].at === t.start + 130 * S);
  const lastAct = t.start + 90 * S;
  check('last touch is after last activity', touches[1].at >= lastAct);
});
run(t => { // no activity -> no trailing
  t.advance(70 * S); t.act(); t.advance(5 * M);
  check('no trailing touch without new activity', t.posts.filter(p => p.path === 'touch').length === 1);
});
run(t => { // idle sign-out at 10 min
  t.advance(9 * M + 50 * S);
  check('still signed in before 10 min', !t.posts.some(p => p.path.startsWith('leave')));
  t.advance(30 * S);
  const leave = t.posts.find(p => p.path.startsWith('leave'));
  check('leave?idle=true within 15 s after 10 min', !!leave && leave.path === 'leave?idle=true' && leave.at - t.start <= 10 * M + 15 * S);
  check('session change broadcast', t.store['hub.sessionChanged'] !== undefined);
});
run(t => { // other tab activity resets idle (PM-2)
  t.advance(8 * M); t.store['hub.lastActivity'] = String(t.now()); t.advance(8 * M);
  check('activity in another tab keeps this tab signed in', !t.posts.some(p => p.path.startsWith('leave')));
  t.advance(3 * M);
  check('then idle in all tabs signs out', t.posts.some(p => p.path.startsWith('leave')));
});
run(t => { // activity after limit (e.g. waking laptop) must not revive
  t.advance(12 * M - 15 * S); // interval may not have fired yet in a frozen tab: simulate by acting right after
  t.act();
  check('late activity triggers leave, not touch', t.posts.some(p => p.path.startsWith('leave')) && !t.posts.some(p => p.path === 'touch'));
});
process.exit(failed ? 1 : 0);
