// QA harness for wwwroot/js/portal/portal.js (T-105). Usage: node qa-portal-checks.js <path to portal.js>
// Loads the script in a fake DOM with a fake clock, like the Dev harness, and adds the TP-REQ-001 edge cases.
const fs = require('fs'); const vm = require('vm');
const SRC = fs.readFileSync(process.argv[2], 'utf8');
const S = 1000, M = 60 * S;
let failed = 0;
const check = (name, cond) => { console.log((cond ? 'ok   ' : 'FAIL ') + name); if (!cond) failed++; };

function run(opts, scenario) {
  if (typeof opts === 'function') { scenario = opts; opts = {}; }
  let now = 1_000_000; const timers = []; const posts = []; const listeners = {}; const store = {}; let reloads = 0;
  const doc = { hidden: false };
  const el = (attrs) => ({ getAttribute: k => attrs[k] ?? null, addEventListener() {}, querySelectorAll: () => [], classList: { toggle() {}, add() {}, remove() {} } });
  const root = el({ 'data-signed-in': opts.signedIn === false ? 'false' : 'true', 'data-idle-seconds': '600' });
  const ls = opts.brokenStorage
    ? { getItem() { throw new Error('denied'); }, setItem() { throw new Error('denied'); } }
    : { getItem: k => store[k] ?? null, setItem: (k, v) => { store[k] = v; } };
  const ctx = {
    Date: { now: () => now },
    setTimeout: (fn, ms) => { const t = { at: now + ms, fn, done: false }; timers.push(t); return t; },
    clearTimeout: t => { if (t) t.done = true; },
    setInterval: (fn, ms) => { const tick = () => { fn(); timers.push({ at: now + ms, fn: tick, done: false }); }; timers.push({ at: now + ms, fn: tick, done: false }); },
    parseInt, isNaN, String, Math, Array, Object,
    HubApi: { post: (path) => { posts.push({ path, at: now }); return Promise.resolve({ status: 204 }); } },
    document: Object.assign(doc, {
      getElementById: id => id === 'pt-root' ? root : null,
      addEventListener: (n, f) => (listeners[n] = listeners[n] || []).push(f),
    }),
    window: { localStorage: ls, addEventListener: (n, f) => (listeners[n] = listeners[n] || []).push(f), location: { reload: () => reloads++ } },
  };
  vm.createContext(ctx); vm.runInContext(SRC, ctx);
  const advance = ms => { const end = now + ms; for (;;) { const due = timers.filter(t => !t.done && t.at <= end).sort((a, b) => a.at - b.at)[0]; if (!due) break; now = due.at; due.done = true; due.fn(); } now = end; };
  const jump = ms => { now += ms; };            // time passes but no timer fires (frozen/hidden tab, sleeping laptop)
  const fire = n => (listeners[n] || []).forEach(f => f({}));
  const left = () => posts.some(p => p.path.startsWith('leave'));
  const touches = () => posts.filter(p => p.path === 'touch');
  return scenario({ advance, jump, fire, posts, store, left, touches, doc, start: 1_000_000, now: () => now, listeners, reloads: () => reloads });
}

// TC-13.2: every activity type resets the 10-minute counter (pointerdown, keydown, touchstart, mousemove, scroll)
for (const ev of ['pointerdown', 'keydown', 'touchstart', 'mousemove', 'scroll']) {
  run(t => {
    t.advance(9 * M + 59 * S); t.fire(ev);
    t.advance(9 * M + 50 * S);
    check(`TC-13.2 ${ev} at 9:59 resets the counter (still signed in 9:50 later)`, !t.left());
    t.advance(30 * S);
    check(`TC-13.2 ${ev}: leaves 10 min after the last activity`, t.left());
  });
}
// TC-13.3 boundary: activity just before 10:00 counts, at 10:00 does not
run(t => { t.jump(10 * M - 1 * S); t.fire('pointerdown'); check('TC-13.3 activity at 9:59 keeps the session (no leave)', !t.left()); });
run(t => { t.jump(10 * M); t.fire('pointerdown'); check('TC-13.3 activity at exactly 10:00 triggers leave, not a revive', t.left() && t.touches().length === 0); });
// TC-13.4: hidden tab / sleeping laptop, timers frozen, coming back later
run(t => { t.doc.hidden = true; t.jump(15 * M); t.doc.hidden = false; t.fire('visibilitychange');
  check('TC-13.4 visibilitychange after 15 min away leaves immediately', t.left()); });
run(t => { t.jump(15 * M); t.fire('focus'); check('TC-13.4 window focus after 15 min away leaves immediately', t.left()); });
run(t => { t.doc.hidden = true; t.jump(15 * M); t.fire('visibilitychange');
  check('TC-13.4 visibilitychange while still hidden does nothing', !t.left()); });
// TC-13.9: leave only once even if several events arrive
run(t => { t.jump(11 * M); t.fire('pointerdown'); t.fire('focus'); t.advance(30 * S); t.fire('keydown');
  check('TC-13.x leave is posted once', t.posts.filter(p => p.path.startsWith('leave')).length === 1); });
// ADR-002 scenario given by Tech Lead: activity at 0:00 and 0:30, idle 9:45, then act -> still signed in
run(t => {
  t.fire('pointerdown'); t.advance(30 * S); t.fire('pointerdown'); t.advance(9 * M + 45 * S); t.fire('pointerdown');
  check('TC-13.8 ADR-002 scenario: still signed in at 10:15 from start (activity 0:00, 0:30, then 10:15)', !t.left());
  const tt = t.touches();
  check('TC-13.8 trailing touch came after the last activity before the idle gap (touch at ~1:00)', tt.length >= 1 && tt[0].at - t.start >= 30 * S);
});
// TC-13.8: continuous activity for 30 minutes: never leaves; touches <= 1 per minute
run(t => {
  for (let i = 0; i < 15; i++) { t.fire('pointerdown'); t.advance(2 * M); }
  check('TC-13.8 30 min of activity every 2 min never leaves', !t.left());
  const tt = t.touches(); let ok = true; for (let i = 1; i < tt.length; i++) if (tt[i].at - tt[i - 1].at < 60 * S) ok = false;
  check(`TC-13.8 touches at least 1 min apart (${tt.length} touches)`, ok);
});
// TC-13.8: mousemove storm inside one second does not flood touches
run(t => { t.advance(61 * S); for (let i = 0; i < 500; i++) t.fire('mousemove'); check('TC-13.8 500 mousemove events in the same instant send at most 1 touch', t.touches().length <= 1); });
// PM-2: other tab's activity and other tab's sign-out
run(t => { t.advance(9 * M); t.store['hub.lastActivity'] = String(t.now()); t.advance(9 * M);
  check('PM-2 activity in another tab keeps this tab signed in', !t.left()); });
run(t => { t.fire('storage'); check('PM-2 storage event without key does not crash', true); });
// Storage unavailable (private mode): falls back to per-tab timer, no exception
run({ brokenStorage: true }, t => { t.advance(5 * M); t.fire('pointerdown'); t.advance(9 * M);
  check('TC-13.x broken localStorage: no crash, still signed in 9 min after activity', !t.left());
  t.advance(2 * M); check('TC-13.x broken localStorage: still leaves after 10 min idle', t.left()); });
// Anonymous: no timers, no posts
run({ signedIn: false }, t => { t.advance(30 * M); t.fire('pointerdown'); check('AC-13 anonymous page never posts touch or leave', t.posts.length === 0); });

// fold(): TC-08.2 / 08.6
const body = SRC.match(/function fold\(text\) \{[\s\S]*?\n  \}/)[0];
const fold = new Function(body + '; return fold;')();
const match = (name, q) => fold(name).includes(fold(q));
const cases = [
  ['Toast', 'toa', true], ['Toast', 'TOA', true], ['Toast', ' toa ', true], ['Báo cáo tồn kho', 'bao cao', true], ['Báo cáo tồn kho', 'BÁO CÁO', true],
  ['Bao cao', 'báo', true], ['Đơn hàng', 'don hang', true], ['Đơn hàng', 'đ', true], ['Don hang', 'Đơn', true], ['Đơn hàng', 'd', true],
  ['Báo cáo', 'zzzz', false], ['Toast', '', true], ['Toast', '   ', true],
  ['Báo cáo', 'Báo cáo'.normalize('NFD'), true], ['Báo cáo'.normalize('NFD'), 'bao', true],     // decomposed (NFD) input from IME / paste
  ['a(b', '(', true], ['a.*b', '.*', true], ['a\\b', '\\', true], ['Toast', '[', false], ['Kế hoạch', 'ke hoach', true],
  ['Phòng QC', 'phong', true], ['Phòng QC', 'qc', true], ['Toast 😀', '😀', true], ['Toast', 'toasts', false],
  ['Sản xuất', 'san xuat', true], ['Sản xuất', 'sản xuất', true],
];
for (const [name, q, exp] of cases) check(`TC-08.x fold: "${name}" contains "${q}" -> ${exp}`, match(name, q) === exp);
check('TC-08.6 fold(null/undefined) does not throw', (() => { try { fold(null); fold(undefined); return true; } catch (e) { return false; } })());

console.log(failed ? `\n${failed} FAILED` : '\nall ok');
process.exit(failed ? 1 : 0);
