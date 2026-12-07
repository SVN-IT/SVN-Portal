/**
 * POP - /pop: in tem thùng POP bằng tay (Features/Pop), clone từ Walter Inbox.
 * Mã NV (1 lần, nhớ trong tab) -> chọn mẫu tem (mở WO thì tự chọn theo mã sản phẩm, "F8W974btPNK AP1" -> mẫu "F8W974btPNK") -> nhập PO (chỉ số)
 * + chọn ngày (mặc định hôm nay) -> mã tuần WWYY cho {WEEK_CODE} -> xem trước -> in (modal Cấu hình máy in dùng chung).
 * Giá trị lưu trong mẫu (Part Number, Description, UPC, CP QTY) luôn khoá (sửa ở Quản trị → Mẫu tem). PO / ngày sản xuất nhập xong tự khoá,
 * bấm ổ khoá để sửa, bấm ra ngoài thì khoá lại. Bảng Đã in gần đây chỉ xem (không In lại).
 * Mất kết nối server (02/12/2026, người dùng chốt; giống trạm /toast): icon mạng (ping 10 giây, mất thì 30 giây), mọi mẫu POP lưu sẵn trên máy
 * (api/offline: ZPL theo DPI đã điền giá trị trong mẫu, còn {PO} / {WEEK_CODE}), in thẳng tới máy in (HTTP /pstprnt, Server TCP thì /pstprnt rồi agent),
 * mỗi lần in lưu hàng chờ localStorage, có kết nối lại thì gửi lên (api/offline/sync) ghi log. Không tải lại trang khi mất kết nối.
 */
(function () {
  'use strict';

  const cfg = window.PopPage;
  const MAX_COPIES = 200;
  const DPMM_BY_DPI = { 300: 12, 600: 24 };
  const EMP_KEY = 'toast.pop.employee';
  const INPUT_KEYS = ['PO', 'WEEK_CODE'];
  const OFFLINE_KEY = 'toast.pop.offline';   // mẫu tem lưu sẵn { savedAt, templates }
  const OUTBOX_KEY = 'toast.pop.outbox';     // các lần in lúc mất kết nối chưa gửi lên server
  const PING_MS = 10000, PING_OFFLINE_MS = 30000, PING_TIMEOUT_MS = 5000, API_TIMEOUT_MS = 15000;
  const OFFLINE_REFRESH_MS = 5 * 60 * 1000;  // lưu lại mẫu tem mỗi 5 phút khi có kết nối
  const CLOCK_WARN_MS = 5 * 60 * 1000, CLOCK_BLOCK_MS = 60 * 60 * 1000;
  // Nhãn cột Lấy từ (màu giống Menu → In tem ở trạm)
  const SOURCE_LABEL = {
    template: ['secondary', 'mẫu tem'], wo: ['info', 'Viindoo'], auto: ['success', 'tự sinh'], input: ['primary', 'nhập'], manual: ['warning', 'nhập tay']
  };
  const notyf = window.notyf;
  let token = document.querySelector('input[name="__RequestVerificationToken"]').value;

  const $ = function (id) { return document.getElementById(id); };
  const el = {
    empForm: $('po-emp-form'), emp: $('po-emp'), empShow: $('po-emp-show'), empName: $('po-emp-name'), empChange: $('po-emp-change'),
    woForm: $('po-wo-form'), woLock: $('po-wo-lock'), wo: $('po-wo'), woOpen: $('po-wo-open'), woClear: $('po-wo-clear'), woInfo: $('po-wo-info'), woWarn: $('po-wo-warn'), woProblem: $('po-wo-problem'),
    tplQ: $('po-tpl-q'), tplSearch: $('po-tpl-search'), tplToggle: $('po-tpl-toggle'), tplLock: $('po-tpl-lock'), tpls: $('po-tpls'), tplWarn: $('po-tpl-warn'),
    inputs: $('po-inputs'), inputsEmpty: $('po-inputs-empty'), po: $('po-po'), date: $('po-date'), week: $('po-week'), weekText: $('po-week-text'),
    vars: $('po-vars'), poLock: $('po-po-lock'), dateLock: $('po-date-lock'), poGroup: $('po-po-group'), dateGroup: $('po-date-group'),
    net: $('st-net'), netAlert: $('po-net-alert'),
    printerSummary: $('po-printer-summary'), configOpen: $('po-config-open'),
    copies: $('po-copies'), copiesMinus: $('po-copies-minus'), copiesPlus: $('po-copies-plus'),
    print: $('po-print'), hint: $('po-hint'), result: $('po-result'), job: $('po-job'),
    recent: $('po-recent'), recentCode: $('po-recent-code')
  };

  const state = {
    employee: loadEmployee(), // { code, name }
    wo: null,                 // WO đang mở (hiển thị), null = in không theo WO
    woData: null,             // dữ liệu WO gửi lại server khi chọn mẫu
    templates: [],            // mọi mẫu Công đoạn POP
    template: null,
    woLocked: false,          // đã mở WO thì khoá ô WO (03/12/2026, người dùng chốt), mở khoá mới đổi / bỏ WO
    tplLocked: false,         // đã chọn mẫu thì khoá: chỉ hiện mẫu đó, mở khoá mới chọn mẫu khác
    vars: [],                 // [{ key, label, source, value, optional, locked }]
    // PO / ngày người in nhập: giữ khi đổi mẫu / WO
    po: '',
    date: today(),
    // PO / ngày: nhập xong tự khoá, bấm ổ khoá để sửa
    poLocked: false,
    dateLocked: true,
    recent: [],               // Đã in gần đây (server) của mẫu đang chọn
    printing: false
  };

  // ===== API =====

  // Lỗi không tới được server (mất mạng, server tắt / đang deploy, 502–504): err.network = true, icon mạng đỏ
  function networkError(message) {
    const e = new Error(message || 'Mất kết nối server.');
    e.network = true;
    return e;
  }

  // Deploy / khởi động lại server làm mã chống giả mạo cũ hết hạn (400): lấy mã mới từ trang rồi gửi lại 1 lần (giống trạm)
  async function refreshToken() {
    const res = await fetch(cfg.apiUrl.replace(/\/api$/, ''), { cache: 'no-store', signal: AbortSignal.timeout(10000) });
    const m = /name="__RequestVerificationToken"[^>]*value="([^"]+)"/.exec(await res.text());
    if (!m) throw new Error('Không lấy được mã xác thực mới.');
    token = m[1];
    const input = document.querySelector('input[name="__RequestVerificationToken"]');
    if (input) input.value = token;
  }

  async function api(path, body, timeoutMs, retried, keepalive) {
    let res;
    try {
      res = await fetch(cfg.apiUrl + path, Object.assign({ signal: AbortSignal.timeout(timeoutMs || API_TIMEOUT_MS), cache: 'no-store', keepalive: !!keepalive },
        body === undefined ? { headers: { 'X-Requested-With': 'XMLHttpRequest' } } : {
          method: 'POST',
          headers: { 'Content-Type': 'application/json', 'X-Requested-With': 'XMLHttpRequest', 'RequestVerificationToken': token },
          body: JSON.stringify(body)
        }));
    } catch (err) {
      setOnline(false);
      throw networkError(err && err.name === 'TimeoutError' ? 'Server không trả lời (quá giờ chờ).' : 'Mất kết nối server.');
    }
    if (res.status >= 502 && res.status <= 504) { setOnline(false); throw networkError('Mất kết nối server (' + res.status + ').'); }
    if (res.status === 400 && body !== undefined && !retried) {
      try { await refreshToken(); } catch (e) { throw new Error('Lỗi máy chủ (400).'); }
      return api(path, body, timeoutMs, true, keepalive);
    }
    // Ping tự quyết trạng thái (server lên nhưng DB không được vẫn là mất kết nối)
    if (path !== '/ping') setOnline(true);
    if (!res.ok) throw new Error('Lỗi máy chủ (' + res.status + ').');
    return res.json();
  }

  // Khung xem trước gọi previewUrl với chính hàm request này (đường dẫn đầy đủ)
  async function request(url, options) {
    if (net.online === false) throw new Error('Mất kết nối server: không xem trước được (vẫn in được).');
    let res;
    try {
      res = await fetch(url, Object.assign({ headers: { 'Content-Type': 'application/json', 'X-Requested-With': 'XMLHttpRequest', 'RequestVerificationToken': token } }, options));
    } catch (err) {
      throw new Error('Mất kết nối server: không xem trước được.');
    }
    if (!res.ok) throw new Error('Lỗi máy chủ (' + res.status + ').');
    return res.json();
  }

  // ===== Mạng: icon, đồng hồ, mẫu tem lưu sẵn, hàng chờ =====

  const net = { online: null, skewMs: null, clockWarned: false };

  function setOnline(on) {
    if (net.online === on) return;
    const wasOffline = net.online === false;
    net.online = on;
    el.net.className = 'badge st-net ' + (on ? 'bg-label-success' : 'bg-danger');
    el.net.innerHTML = '<i class="icon-base ti ' + (on ? 'tabler-wifi' : 'tabler-wifi-off') + '"></i>';
    const text = on ? 'Có mạng: server và cơ sở dữ liệu đang kết nối' : 'Mất mạng: không ghi được dữ liệu lên server (mất mạng tới server hoặc server mất kết nối DB)';
    el.net.title = text;
    el.net.setAttribute('aria-label', text);
    renderNetAlert();
    updatePrintState();
    if (on && wasOffline) {
      notyf.success('Đã kết nối lại server');
      syncOutbox();
      saveOfflineTemplates();
      loadTemplates();
      // Mẫu đang chọn lấy từ bản lưu trên máy: lấy lại từ server (xem trước, Đã in gần đây)
      if (state.template && state.template.offline) loadContext(state.template.id);
    }
  }

  function renderNetAlert() {
    const pending = outboxRead().length;
    const off = net.online === false;
    el.netAlert.classList.toggle('d-none', !off && !pending);
    el.netAlert.className = 'alert mb-4 ' + (off ? 'alert-warning' : 'alert-info') + (!off && !pending ? ' d-none' : '');
    el.netAlert.innerHTML = off
      ? '<div class="fw-medium"><i class="icon-base ti tabler-wifi-off me-1"></i>Mất kết nối server Toast</div>' +
        '<div class="small">Vẫn in tem bình thường bằng mẫu đã lưu trên máy (không xem trước, không mở WO). Có kết nối lại sẽ tự gửi lịch sử in lên server.' +
        ' <strong>Không đóng tab, không tải lại trang</strong> đến khi có kết nối lại.' + (pending ? ' Còn ' + pending + ' lần in chưa gửi.' : '') + '</div>'
      : '<i class="icon-base ti tabler-cloud-upload me-1"></i>Đang gửi ' + pending + ' lần in lúc mất kết nối lên server...';
  }

  // Giờ server -> độ lệch đồng hồ máy này (tem in khi mất kết nối ghi giờ máy này); lệch nhiều thì báo 1 lần
  function noteServerTime(now) {
    const t = now ? new Date(now).getTime() : NaN;
    if (isNaN(t)) return;
    net.skewMs = Date.now() - t;
    if (Math.abs(net.skewMs) > CLOCK_WARN_MS && !net.clockWarned) {
      net.clockWarned = true;
      notyf.error('Đồng hồ máy này lệch giờ server khoảng ' + Math.round(Math.abs(net.skewMs) / 60000) + ' phút. Chỉnh lại giờ máy' +
        (Math.abs(net.skewMs) > CLOCK_BLOCK_MS ? ' (lệch quá 1 giờ nên sẽ không in khi mất kết nối).' : '.'));
    }
  }

  async function ping() {
    try {
      const res = await api('/ping', undefined, PING_TIMEOUT_MS);
      noteServerTime(res.now);
      setOnline(!!res.db);
      if (res.db) {
        syncOutbox();
        const saved = offlineRead();
        if (!saved || Date.now() - (saved.savedAt || 0) > OFFLINE_REFRESH_MS) saveOfflineTemplates();
      }
    } catch (e) { /* api đã đổi icon */ }
  }

  let pingTimer = null;
  async function pingLoop() {
    clearTimeout(pingTimer);
    await ping();
    pingTimer = setTimeout(pingLoop, net.online === false ? PING_OFFLINE_MS : PING_MS);
  }

  function readJson(key) {
    try { return JSON.parse(localStorage.getItem(key) || 'null'); } catch (e) { return null; }
  }
  function writeJson(key, value) {
    try { localStorage.setItem(key, JSON.stringify(value)); return true; } catch (e) { return false; }
  }

  // Mẫu tem lưu sẵn: localStorage (giữ qua tải lại trang), không ghi được (đầy / bị chặn) thì giữ trong trang
  let offlineMemory = null;
  function offlineRead() { return offlineMemory || (offlineMemory = readJson(OFFLINE_KEY)); }

  let offlineSaving = false;
  async function saveOfflineTemplates() {
    if (offlineSaving) return;
    offlineSaving = true;
    try {
      const res = await api('/offline');
      if (!res.success) return;
      offlineMemory = { savedAt: Date.now(), templates: res.templates || [] };
      writeJson(OFFLINE_KEY, offlineMemory);
    } catch (e) { /* lần ping sau thử lại */ } finally {
      offlineSaving = false;
    }
  }

  function offlineTemplate(id) {
    const saved = offlineRead();
    return saved && (saved.templates || []).find(function (t) { return t.id === id; });
  }

  // Hàng chờ: mỗi lần in lúc mất kết nối 1 dòng
  function outboxRead() { return readJson(OUTBOX_KEY) || []; }
  function outboxWrite(list) {
    if (!writeJson(OUTBOX_KEY, list)) notyf.error('Không lưu được lịch sử in trên máy (bộ nhớ trình duyệt đầy / bị chặn).');
    renderNetAlert();
  }

  let syncing = false;
  async function syncOutbox(keepalive) {
    if (syncing || net.online === false) return;
    const list = outboxRead();
    if (!list.length) return;
    syncing = true;
    try {
      const batch = list.slice(0, 100);
      const res = await api('/offline/sync', { items: batch }, undefined, false, keepalive);
      if (!res.success) throw new Error(res.error);
      const sent = new Set(batch.map(function (e) { return e.key; }));
      outboxWrite(outboxRead().filter(function (e) { return !sent.has(e.key); }));
      notyf.success('Đã gửi ' + batch.length + ' lần in lúc mất kết nối lên server');
      await loadRecent();
    } catch (e) { /* lần ping sau gửi lại; server bỏ dòng đã ghi */ } finally {
      syncing = false;
    }
    if (outboxRead().length && net.online && !keepalive) setTimeout(syncOutbox, 1000);
  }

  // ===== Nhân viên =====

  function loadEmployee() {
    try { return JSON.parse(sessionStorage.getItem(EMP_KEY) || 'null'); } catch (e) { return null; }
  }

  function renderEmployee() {
    const e = state.employee;
    el.empForm.classList.toggle('d-none', !!e);
    el.empShow.classList.toggle('d-none', !e);
    el.empShow.classList.toggle('d-flex', !!e);
    el.empName.textContent = e ? e.code + (e.name ? ' · ' + e.name : '') : '';
    updatePrintState();
  }

  async function confirmEmployee(ev) {
    ev.preventDefault();
    const digits = el.emp.value.trim();
    el.emp.classList.remove('is-invalid');
    try {
      let res;
      try {
        res = await api('/employee', { code: 'SVN' + digits });
      } catch (err) {
        // Mất kết nối: chỉ kiểm dạng SVN + 4 số, server ghi log khi có kết nối lại
        if (!err.network) throw err;
        if (!/^\d{4}$/.test(digits)) throw new Error('Mã nhân viên phải có dạng SVNxxxx (x là số), VD SVN0215.');
        res = { success: true, code: 'SVN' + digits, name: null };
      }
      if (!res.success) throw new Error(res.error);
      state.employee = { code: res.code, name: res.name };
      try { sessionStorage.setItem(EMP_KEY, JSON.stringify(state.employee)); } catch (e) { /* chỉ dùng trong trang */ }
      renderEmployee();
      el.wo.focus();
    } catch (err) {
      el.emp.classList.add('is-invalid');
      notyf.error(err.message);
    }
  }

  function changeEmployee() {
    state.employee = null;
    try { sessionStorage.removeItem(EMP_KEY); } catch (e) { /* bỏ qua */ }
    el.emp.value = '';
    renderEmployee();
    el.emp.focus();
  }

  // ===== WO =====

  async function openWo(ev) {
    ev.preventDefault();
    if (state.wo && state.woLocked) return;
    const code = el.wo.value.trim();
    if (!code) { el.wo.focus(); return; }
    if (net.online === false) { notyf.error('Mất kết nối server: chưa mở được WO. Tìm mẫu tem theo mã sản phẩm để in.'); return; }
    setBusy(el.woOpen, true, 'Đang mở...');
    try {
      const res = await api('/wo?wo=' + encodeURIComponent(code));
      if (!res.success) throw new Error(res.error);
      state.wo = res.wo;
      state.woData = res.woData;
      state.woLocked = true;
      el.wo.value = res.wo.name;
      showTemplateSearch(false);
      renderWo(res.woWarnings || [], res.problem);
      // Có mẫu đúng sản phẩm: chọn luôn. Không có: bỏ mẫu đang chọn (tránh in nhầm mẫu), người in chọn mẫu khác nếu muốn
      if (res.context) applyContext(res.context);
      else clearTemplate();
    } catch (err) {
      notyf.error(err.message);
    } finally {
      setBusy(el.woOpen, false, '<i class="icon-base ti tabler-search me-1"></i>Mở');
      renderWoLock();
    }
  }

  // Bỏ WO: in không theo WO, mẫu đang chọn lấy lại giá trị theo sản phẩm Viindoo
  function clearWo() {
    state.wo = null;
    state.woData = null;
    state.woLocked = false;
    el.wo.value = '';
    showTemplateSearch(true);
    renderWo([], null);
    if (state.template) loadContext(state.template.id);
    el.wo.focus();
  }

  // Ô WO: khoá khi đã mở WO (chỉ đọc, nút Mở / Bỏ WO tắt), ổ khoá mở để đổi
  function renderWoLock() {
    const locked = !!state.wo && state.woLocked;
    el.wo.readOnly = locked;
    el.wo.classList.toggle('po-locked', locked);
    el.woOpen.disabled = locked;
    el.woClear.disabled = !state.wo || locked;
    el.woLock.classList.toggle('d-none', !state.wo);
    el.woLock.className = 'btn ' + (locked ? 'btn-label-secondary' : 'btn-label-warning') + (state.wo ? '' : ' d-none');
    el.woLock.innerHTML = '<i class="icon-base ti ' + (locked ? 'tabler-lock' : 'tabler-lock-open') + '"></i>';
    const text = locked ? 'Mở khoá để đổi WO' : 'Khoá WO ' + (state.wo ? state.wo.name : '');
    el.woLock.title = text;
    el.woLock.setAttribute('aria-label', text);
  }

  function toggleWoLock() {
    if (!state.wo) return;
    state.woLocked = !state.woLocked;
    if (state.woLocked) el.wo.value = state.wo.name;
    renderWoLock();
    if (!state.woLocked) { el.wo.focus(); el.wo.select(); }
  }

  // Mở khoá rồi bấm ra ngoài mà chưa mở WO mới: khoá lại, trả ô về WO đang mở
  function autoLockWo() {
    setTimeout(function () {
      if (!state.wo || state.woLocked || el.woForm.contains(document.activeElement)) return;
      state.woLocked = true;
      el.wo.value = state.wo.name;
      renderWoLock();
    }, 0);
  }

  function renderWo(warnings, problem) {
    const w = state.wo;
    renderWoLock();
    el.woInfo.classList.toggle('d-none', !w);
    el.woWarn.classList.toggle('d-none', !warnings.length);
    el.woWarn.innerHTML = warnings.map(esc).join('<br>');
    el.woProblem.classList.toggle('d-none', !problem);
    el.woProblem.textContent = problem || '';
    if (!w) { el.woInfo.innerHTML = ''; return; }
    el.woInfo.innerHTML =
      row('Lệnh', '<span class="fw-medium">' + esc(w.name) + '</span>') +
      row('Sản phẩm', '<span class="fw-medium">' + esc(w.productCode) + '</span><div class="text-muted">' + esc(w.productName) + '</div>') +
      row('SL lệnh', esc(w.productQty)) +
      row('Đơn bán', orDash(w.saleOrder));
    function row(label, value) { return '<dt>' + label + '</dt><dd>' + value + '</dd>'; }
    function orDash(v) { return esc(v) || '<span class="text-muted">—</span>'; }
  }

  // ===== Mẫu tem =====

  // Ô tìm mẫu: ẩn khi đang mở WO (hiện mẫu của WO, nút Tìm mẫu khác), hiện khi không có WO
  function showTemplateSearch(show) {
    el.tplSearch.classList.toggle('d-none', !show || isTplLocked());
    el.tplToggle.classList.toggle('d-none', show || !state.wo || isTplLocked());
    if (!show) el.tplQ.value = '';
    renderTemplates();
  }

  async function loadTemplates() {
    try {
      const res = await api('/templates');
      state.templates = res.templates || [];
    } catch (err) {
      // Mất kết nối: danh sách mẫu đã lưu trên máy
      const saved = err.network && offlineRead();
      if (saved) state.templates = (saved.templates || []).map(function (t) { return { id: t.id, defaultCode: t.defaultCode, type: t.type, size: t.size, dpi: t.dpi }; });
      else notyf.error(err.message);
    }
    renderTemplates();
  }

  // Giống màn In tem admin: có ô tìm (gõ mã) thì hiện kết quả tìm; không thì mẫu của sản phẩm thuộc WO đang mở (+ mẫu đang chọn).
  // Không liệt kê hết mẫu. Đang mở WO thì ẩn ô tìm, bấm "Tìm mẫu khác" để hiện
  function isTplLocked() { return !!state.template && state.tplLocked; }

  // Ổ khoá mẫu tem (người dùng chốt 03/12/2026): khoá = ẩn ô tìm, chỉ hiện mẫu đang chọn (không bấm được); mở khoá = tìm / chọn như cũ, chọn xong tự khoá
  function renderTplLock() {
    const locked = isTplLocked();
    el.tplLock.classList.toggle('d-none', !state.template);
    el.tplLock.className = 'btn btn-sm ' + (locked ? 'btn-label-secondary' : 'btn-label-warning') + (state.template ? '' : ' d-none');
    el.tplLock.innerHTML = '<i class="icon-base ti ' + (locked ? 'tabler-lock' : 'tabler-lock-open') + ' me-1"></i>' + (locked ? 'Đã khoá' : 'Đang mở');
    el.tplLock.title = locked ? 'Mở khoá để chọn mẫu tem khác' : 'Khoá mẫu tem đang chọn';
    if (locked) {
      el.tplSearch.classList.add('d-none');
      el.tplToggle.classList.add('d-none');
    }
  }

  function toggleTplLock() {
    if (!state.template) return;
    state.tplLocked = !state.tplLocked;
    if (state.tplLocked) { el.tplQ.value = ''; renderTemplates(); return; }
    // Mở khoá: hiện ô tìm (kể cả đang mở WO)
    el.tplSearch.classList.remove('d-none');
    el.tplToggle.classList.add('d-none');
    renderTemplates();
    el.tplQ.focus();
  }

  function renderTemplates() {
    renderTplLock();
    if (isTplLocked()) {
      const t = state.template;
      el.tpls.innerHTML = '<label class="po-tpl is-selected is-locked">' +
        '<input class="form-check-input mt-0" type="radio" name="po-tpl" value="' + t.id + '" checked disabled />' +
        '<span class="flex-grow-1"><span class="fw-medium text-heading">' + esc(t.defaultCode) + '</span>' +
        ' <span class="text-muted small ms-1">' + esc(t.type) + ' · ' + esc(t.size) + ' · ' + t.dpi + ' dpi</span></span>' +
        '<i class="icon-base ti tabler-lock text-muted"></i></label>';
      return;
    }
    const q = el.tplQ.value.trim().toUpperCase();
    const searching = !el.tplSearch.classList.contains('d-none') && !!q;
    const selected0 = state.template && state.template.id;
    const woCode = state.wo ? String(state.wo.productCode || '').toUpperCase() : '';
    const woHead = woCode.split(' ')[0];
    const list = state.templates.filter(function (t) {
      return searching ? t.defaultCode.toUpperCase().indexOf(q) >= 0 : (woCode && (t.defaultCode.toUpperCase() === woCode || t.defaultCode.toUpperCase() === woHead)) || t.id === selected0;
    });
    if (!list.length) {
      el.tpls.innerHTML = '<div class="po-empty">' + (searching ? 'Không tìm thấy mẫu tem nào khớp "' + esc(el.tplQ.value.trim()) + '"'
        : state.wo ? 'Sản phẩm ' + esc(state.wo.productCode) + ' chưa có mẫu tem. Bấm Tìm mẫu khác, hoặc thêm ở Quản trị → Mẫu tem.'
          : 'Nhập WO hoặc tìm theo mã sản phẩm để hiện các mẫu tem') + '</div>';
      return;
    }
    const selected = state.template && state.template.id;
    el.tpls.innerHTML = list.map(function (t) {
      const on = t.id === selected;
      return '<label class="po-tpl' + (on ? ' is-selected' : '') + '">' +
        '<input class="form-check-input mt-0" type="radio" name="po-tpl" value="' + t.id + '"' + (on ? ' checked' : '') + ' />' +
        '<span class="flex-grow-1"><span class="fw-medium text-heading">' + esc(t.defaultCode) + '</span>' +
        ' <span class="text-muted small ms-1">' + esc(t.type) + ' · ' + esc(t.size) + ' · ' + t.dpi + ' dpi</span></span></label>';
    }).join('');
  }

  // Chọn mẫu: giá trị lưu trong mẫu (+ WO đang mở nếu có)
  async function loadContext(id) {
    if (net.online === false) { offlineContext(id); return; }
    try {
      const res = await api('/context', { templateId: id, wo: state.woData });
      if (!res.success) throw new Error(res.error);
      applyContext(res);
    } catch (err) {
      if (err.network) offlineContext(id);
      else notyf.error(err.message);
    }
  }

  // Mất kết nối: mẫu đã lưu trên máy (không ZPL gốc nên không xem trước)
  function offlineContext(id) {
    const t = offlineTemplate(id);
    if (!t) { notyf.error('Mẫu tem này chưa lưu trên máy nên chưa dùng được khi mất kết nối server.'); renderTemplates(); return; }
    applyContext({
      template: { id: t.id, defaultCode: t.defaultCode, type: t.type, size: t.size, dpi: t.dpi, zplData: '', offline: true },
      variables: t.variables,
      warnings: t.error ? ['Mẫu tem chưa in được: ' + t.error] : [],
      recent: state.template && state.template.id === id ? state.recent : []
    });
  }

  function applyContext(ctx) {
    // Giữ giá trị gõ tay khi đổi mẫu / bỏ WO (PO, ngày nằm ở state)
    const keep = {};
    state.vars.forEach(function (v) {
      if (v.source === 'manual' && String(v.value || '').trim()) keep[v.key.toUpperCase()] = v.value;
    });
    state.template = ctx.template;
    state.tplLocked = true;
    state.vars = (ctx.variables || []).map(function (v) {
      const key = v.key.toUpperCase();
      if (v.source === 'manual' && keep[key]) v.value = keep[key];
      if (v.source === 'input') v.value = key === 'PO' ? state.po : key === 'WEEK_CODE' ? weekCode(state.date) : v.value;
      // Luôn khoá (người dùng chốt 02/12/2026): giá trị trên tem chỉ sửa ở Quản trị → Mẫu tem
      return Object.assign({}, v, { locked: true });
    });
    const warnings = ctx.warnings || [];
    el.tplWarn.classList.toggle('d-none', !warnings.length);
    el.tplWarn.innerHTML = warnings.map(esc).join('<br>');
    renderTemplates();
    renderInputs();
    renderVars();
    renderRecent(ctx.recent || []);
    clearResult();
    preview.reset();
    refresh();
  }

  function clearTemplate() {
    state.template = null;
    state.tplLocked = false;
    state.vars = [];
    el.tplWarn.classList.add('d-none');
    renderTemplates();
    renderInputs();
    renderVars();
    renderRecent([]);
    preview.refresh();
    updatePrintState();
  }

  // ===== Thông tin in: PO, ngày -> mã tuần =====

  function findVar(key) {
    return state.vars.find(function (v) { return v.key.toUpperCase() === key; });
  }

  function renderInputs() {
    let any = false;
    el.inputs.querySelectorAll('[data-key]').forEach(function (box) {
      const v = findVar(box.dataset.key);
      box.classList.toggle('d-none', !v);
      if (v) any = true;
    });
    el.inputs.classList.toggle('d-none', !any);
    el.inputsEmpty.classList.toggle('d-none', any);
    el.inputsEmpty.textContent = state.template ? 'Mẫu tem không có {PO}, {WEEK_CODE}' : 'Chọn mẫu tem để nhập thông tin';
    const po = findVar('PO'), week = findVar('WEEK_CODE');
    el.po.value = po ? po.value : state.po;
    setDateValue(state.date);
    el.week.value = week ? week.value : weekCode(state.date);
    el.weekText.textContent = week && week.source === 'template' ? 'Lấy từ mẫu tem' : weekHint(state.date);
    renderLocks();
    markInputs();
  }

  // PO / ngày: khoá (chỉ đọc) khi đã có giá trị, bấm ổ khoá để sửa, bấm ra ngoài thì khoá lại. Giá trị lưu trong mẫu tem: khoá hẳn
  function renderLocks() {
    const po = findVar('PO'), week = findVar('WEEK_CODE');
    lockUi(el.po, el.poLock, state.poLocked, !!po && po.source === 'template', 'PO');
    lockUi(dateInput(), el.dateLock, state.dateLocked, !!week && week.source === 'template', 'ngày sản xuất');
    if (datePicker) {
      datePicker.set('clickOpens', !dateInput().readOnly);
      if (dateInput().readOnly) datePicker.close();
    }
  }

  // Ngày sản xuất hiện dd/mm/yyyy (flatpickr: ô hiện altInput, ô gốc giữ yyyy-mm-dd). <input type="date"> hiện theo ngôn ngữ máy (mm/dd/yyyy) nên không dùng
  const datePicker = window.flatpickr ? flatpickr(el.date, {
    dateFormat: 'Y-m-d', altInput: true, altFormat: 'd/m/Y', allowInput: false, disableMobile: true,
    locale: { firstDayOfWeek: 1 },
    onChange: function () { onDateChange(); },
    onClose: function () { autoLock('date'); }
  }) : null;

  function dateInput() { return datePicker ? datePicker.altInput : el.date; }

  function setDateValue(v) {
    if (datePicker) datePicker.setDate(v || null, false, 'Y-m-d');
    else el.date.value = v;
  }

  function lockUi(input, btn, locked, fixed, label) {
    const ro = locked || fixed;
    input.readOnly = ro;
    input.classList.toggle('po-locked', ro);
    input.tabIndex = ro ? -1 : 0;
    btn.disabled = fixed;
    btn.className = 'btn ' + (ro ? 'btn-label-secondary' : 'btn-label-warning');
    btn.innerHTML = '<i class="icon-base ti ' + (ro ? 'tabler-lock' : 'tabler-lock-open') + '"></i>';
    const text = fixed ? 'Lấy từ mẫu tem' : ro ? 'Mở khoá để sửa ' + label : 'Khoá ' + label;
    btn.title = text;
    btn.setAttribute('aria-label', text);
  }

  function toggleLock(which) {
    const input = which === 'po' ? el.po : dateInput();
    const key = which === 'po' ? 'poLocked' : 'dateLocked';
    // Đang mở mà trống: không khoá (còn phải nhập)
    if (!state[key] && !input.value.trim()) { input.focus(); return; }
    state[key] = !state[key];
    renderLocks();
    if (!state[key]) {
      input.focus();
      if (which === 'po') input.select();
      else if (datePicker) datePicker.open();
    }
  }

  // Bấm ra ngoài ô (và nút ổ khoá) thì khoá lại nếu đã có giá trị
  function autoLock(which) {
    const group = which === 'po' ? el.poGroup : el.dateGroup;
    const input = which === 'po' ? el.po : dateInput();
    const key = which === 'po' ? 'poLocked' : 'dateLocked';
    setTimeout(function () {
      // Đang mở lịch chọn ngày: chưa khoá (đóng lịch thì khoá)
      if (which === 'date' && datePicker && datePicker.isOpen) return;
      if (group.contains(document.activeElement) || state[key] || !input.value.trim()) return;
      state[key] = true;
      renderLocks();
    }, 0);
  }

  // Ô bắt buộc trống: viền đỏ
  function markInputs() {
    const po = findVar('PO'), week = findVar('WEEK_CODE');
    el.po.classList.toggle('is-invalid', !!po && isMissing(po));
    dateInput().classList.toggle('is-invalid', !!week && isMissing(week));
  }

  // PO: chỉ giữ chữ số (gõ / dán chữ khác bị bỏ)
  function onPoInput() {
    const digits = el.po.value.replace(/\D+/g, '');
    if (digits !== el.po.value) el.po.value = digits;
    state.po = digits;
    const v = findVar('PO');
    if (v && v.source !== 'template') v.value = digits;
    markInputs();
    changed();
  }

  function onDateChange() {
    state.date = el.date.value;
    const v = findVar('WEEK_CODE');
    if (v && v.source !== 'template') v.value = weekCode(state.date);
    el.week.value = v ? v.value : weekCode(state.date);
    el.weekText.textContent = weekHint(state.date);
    markInputs();
    changed();
  }

  // Mã tuần WWYY = Excel WEEKNUM(ngày, 2) + 2 số cuối năm (giống PopService.WeekCode): tuần bắt đầu thứ Hai, tuần 1 = tuần chứa 1/1.
  // VD 30/11/2026 (thứ Hai) -> 4926, 29/11/2026 -> 4826
  function weekCode(d) {
    const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(d || '');
    if (!m) return '';
    const y = +m[1];
    const dayOfYear = Math.round((Date.UTC(y, +m[2] - 1, +m[3]) - Date.UTC(y, 0, 1)) / 86400000) + 1;
    const jan1Offset = (new Date(Date.UTC(y, 0, 1)).getUTCDay() + 6) % 7; // thứ Hai = 0 … Chủ nhật = 6
    return String(Math.floor((dayOfYear - 1 + jan1Offset) / 7) + 1).padStart(2, '0') + String(y % 100).padStart(2, '0');
  }

  function weekHint(d) {
    const code = weekCode(d);
    return code ? 'Tuần ' + code.slice(0, 2) + ' năm 20' + code.slice(2) : 'Chọn ngày';
  }

  function today() {
    const d = new Date();
    const p = function (n) { return String(n).padStart(2, '0'); };
    return d.getFullYear() + '-' + p(d.getMonth() + 1) + '-' + p(d.getDate());
  }

  // ===== Giá trị trên tem =====

  const EMPTY_ROW = function (text) { return '<tr><td colspan="3" class="text-muted small text-center py-3">' + esc(text) + '</td></tr>'; };

  // Bảng Biến · Giá trị (ô + ổ khoá) · Lấy từ, giống mục 3. Biến trên tem của Menu → In tem ở trạm. D/C, QTY, PO nhập ở card 2
  function renderVars() {
    if (!state.template) { el.vars.innerHTML = EMPTY_ROW('Chọn mẫu tem để hiện các giá trị'); return; }
    const list = state.vars.filter(function (v) { return INPUT_KEYS.indexOf(v.key.toUpperCase()) < 0; });
    if (!list.length) { el.vars.innerHTML = EMPTY_ROW('Mẫu tem không có biến khác'); return; }
    el.vars.innerHTML = list.map(function (v) {
      const i = state.vars.indexOf(v);
      const src = SOURCE_LABEL[v.source] || ['secondary', v.source];
      const name = '<td><div class="po-var-name">' + esc(v.label) + '</div><div class="po-var-key">{' + esc(v.key) + '}</div></td>';
      const badge = '<td><span class="badge bg-label-' + src[0] + '">' + src[1] + '</span></td>';
      const missing = isMissing(v);
      const open = !v.locked;
      const lockText = 'Lấy từ mẫu tem, sửa ở Quản trị → Mẫu tem';
      return '<tr>' + name +
        '<td><div class="input-group input-group-sm' + (missing ? ' has-validation' : '') + '">' +
          '<input type="text" class="form-control' + (missing ? ' is-invalid' : '') + (open ? '' : ' po-locked') + '" data-index="' + i + '" value="' + esc(v.value) + '"' +
          (missing ? ' placeholder="Thiếu"' : '') + (open ? '' : ' readonly tabindex="-1"') +
          ' aria-label="' + esc(v.label) + '" />' +
          '<button type="button" class="btn ' + (open ? 'btn-label-warning' : 'btn-label-secondary') + '" data-lock="' + i + '" aria-label="' + esc(lockText) + '" title="' + esc(lockText) + '">' +
            '<i class="icon-base ti ' + (open ? 'tabler-lock-open' : 'tabler-lock') + '"></i></button>' +
        '</div></td>' + badge + '</tr>';
    }).join('');
  }

  // Ổ khoá giữ giao diện như trước nhưng không mở được (người dùng chốt 02/12/2026)
  function onLock(e) {
    const btn = e.target.closest('[data-lock]');
    if (btn) notyf.error('Giá trị trên tem lấy từ mẫu tem, không sửa ở đây. Sửa ở Quản trị → Mẫu tem.');
  }

  function values() {
    const map = {};
    state.vars.forEach(function (v) { map[v.key] = String(v.value || '').trim(); });
    return map;
  }

  // Gõ xong 250 ms thì vẽ lại (không chờ thêm 800 ms của khung xem trước)
  let refreshTimer = null;
  function changed() {
    clearResult();
    updatePrintState();
    clearTimeout(refreshTimer);
    refreshTimer = setTimeout(refresh, 250);
  }

  function refresh() {
    preview.refresh();
    updatePrintState();
  }

  // Mọi biến đều bắt buộc (kể cả biến khai báo Optional): thiếu thì không in
  function isMissing(v) { return !String(v.value || '').trim(); }
  function missing() { return state.vars.filter(isMissing); }

  // ===== Xem trước =====

  const preview = ZplPreview.create('po-preview', {
    previewUrl: cfg.apiUrl + '/preview',
    request: request,
    getSource: function () {
      const t = state.template || {};
      return {
        zplData: t.zplData || '',
        size: t.size,
        dpmm: DPMM_BY_DPI[t.dpi],
        variables: state.vars.map(function (v) { return { key: v.key, value: v.value }; }),
        fileName: (t.defaultCode || 'label').replace(/[^\w.-]+/g, '-')
      };
    }
  });

  // ===== Máy in =====

  const printerConfig = window.ToastPrinterConfig.create({
    printers: cfg.printers,
    agentUrl: cfg.agentUrl,
    testConnection: function (body) { return api('/test-connection', body); },
    notifyError: function (m) { notyf.error(m); },
    onSave: function () { renderPrinter(); clearResult(); }
  });

  function renderPrinter() {
    el.printerSummary.innerHTML = printerConfig.summaryHtml();
    updatePrintState();
  }

  // ===== In =====

  function copies() {
    const n = parseInt(el.copies.value, 10);
    return Math.min(Math.max(isNaN(n) ? 1 : n, 1), MAX_COPIES);
  }

  function updatePrintState() {
    const miss = state.template ? missing() : [];
    let hint = '';
    if (job.active) hint = 'Máy in đang in lô trước: chờ xong, hoặc Huỷ / Bỏ theo dõi.';
    else if (!state.employee) hint = 'Nhập mã nhân viên trước khi in.';
    else if (!state.template) hint = 'Chọn mẫu tem (hoặc mở WO để tự chọn).';
    else if (miss.length) hint = 'Còn thiếu: ' + miss.map(function (v) { return v.label; }).join(', ') + '.';
    else if (!printerConfig.current()) hint = 'Chưa chọn máy in.';
    else if (net.online === false) hint = offlineBlocker() || '';
    el.print.disabled = !!hint || state.printing;
    el.hint.className = hint ? (state.template && (miss.length || net.online === false) ? 'alert alert-warning mb-0 py-2 small' : 'small text-muted') : 'd-none';
    el.hint.innerHTML = hint ? '<i class="icon-base ti tabler-alert-triangle me-1"></i>' + esc(hint) : '';
  }

  async function print() {
    if (el.print.disabled) return;
    const n = copies();
    state.printing = true;
    updatePrintState();
    setBusy(el.print, true, 'Đang in...');
    clearResult();
    try {
      if (net.online === false) {
        const entry = await printOffline(n);
        showResult(entry.uncertain ? 'warning' : 'success', entry.uncertain ? 'tabler-alert-triangle' : 'tabler-circle-check',
          (entry.uncertain ? 'Không rõ đã in chưa · ' : 'Đã in ' + n + ' bản') + (state.po ? ' · P.O.#' + state.po : '') + ' (mất kết nối server)',
          entry.uncertain ? entry.error + ' Chưa ra tem thì bấm In tem lần nữa.' : entry.printTarget + ' · ' + new Date().toLocaleTimeString('vi-VN') + ' · lưu trên máy, có kết nối lại sẽ gửi lên server');
        if (!entry.uncertain) notyf.success('Đã in tem');
        el.copies.value = 1;
        return;
      }
      let res;
      try {
        res = await api('/print', {
          templateId: state.template.id, wo: state.wo && state.wo.name, values: values(), copies: n,
          printer: printerConfig.config(), employeeCode: state.employee.code
        });
      } catch (err) {
        // Mất kết nối giữa chừng: server có thể đã in (Server TCP), không tự in lại để khỏi in đôi
        if (err.network) throw new Error('Mất kết nối server lúc in, không rõ đã in chưa. Xem máy in: chưa ra tem thì bấm In tem lần nữa (in bằng mẫu lưu trên máy).');
        throw err;
      }
      const printed = await deliver(res);
      // Server TCP: máy in trả được trạng thái -> theo dõi Đã in x / n
      const track = printerConfig.config().mode === 'server' && res.logId;
      showResult('success', 'tabler-circle-check', (track ? 'Đã gửi ' : 'Đã in ') + n + ' bản' + (state.po ? ' · P.O.#' + state.po : ''),
        (printed.target || printed.printerName || '') + ' · ' + new Date().toLocaleTimeString('vi-VN'));
      notyf.success(track ? 'Đã gửi lệnh in' : 'Đã in tem');
      el.copies.value = 1;
      if (track) startJob(res.logId, n);
    } catch (err) {
      showResult('danger', 'tabler-circle-x', 'Không in được', err.message);
    } finally {
      state.printing = false;
      setBusy(el.print, false, '<i class="icon-base ti tabler-printer me-2"></i>In tem');
      updatePrintState();
      await loadRecent();
    }
  }

  // ===== In khi mất kết nối server =====

  // Việc in theo máy in đang chọn: HTTP trực tiếp /pstprnt, USB qua Node, TCP qua Node. Server TCP (bình thường server in): gửi HTTP thẳng tới
  // đúng máy in đó, không tới được máy in thì qua agent /print (giống trạm). HTTP quá giờ chờ thì không qua agent (máy in có thể đã nhận).
  function offlineJob(zpl) {
    const c = printerConfig.config(), p = printerConfig.current();
    if (!p) return null;
    if (c.mode !== 'server') return printerConfig.job(zpl);
    return p.ip ? { path: '/pstprnt', zpl: zpl, printerIp: p.ip, fallback: { path: '/print', zpl: zpl, printerIp: p.ip, printerPort: p.port } } : null;
  }

  // Lý do chưa in được khi mất kết nối; null = in được
  function offlineBlocker() {
    if (!state.template) return null;
    const t = offlineTemplate(state.template.id);
    if (!t) return 'Mất kết nối server: mẫu tem này chưa lưu trên máy nên chưa in được.';
    if (t.error) return 'Mẫu tem chưa in được: ' + t.error;
    const p = printerConfig.current();
    if (!p || !offlineJob('')) return 'Chưa chọn máy in.';
    if (!t.zplByDpi || !t.zplByDpi[String(p.dpi)]) return 'Mẫu tem ' + t.dpi + ' dpi không in được trên máy in ' + p.dpi + ' dpi.';
    if (net.skewMs != null && Math.abs(net.skewMs) > CLOCK_BLOCK_MS) return 'Đồng hồ máy lệch giờ server quá 1 giờ: chỉnh giờ máy rồi in.';
    return null;
  }

  // Điền {PO} / {WEEK_CODE} vào ZPL đã lưu, gửi tới máy in, lưu vào hàng chờ. Gửi lỗi: báo, không lưu
  async function printOffline(n) {
    const blocker = offlineBlocker();
    if (blocker) throw new Error(blocker);
    const t = offlineTemplate(state.template.id);
    const p = printerConfig.current();
    const vals = values();
    const upper = {};
    Object.keys(vals).forEach(function (k) { upper[k.toUpperCase()] = vals[k]; });
    const zpl = t.zplByDpi[String(p.dpi)].replace(/\{([A-Za-z_][A-Za-z0-9_]*)\}/g, function (m, k) {
      return Object.prototype.hasOwnProperty.call(upper, k.toUpperCase()) ? upper[k.toUpperCase()] : m;
    });
    if (/\{[A-Za-z_][A-Za-z0-9_]*(:UPC)?(\[\d+(-\d+)?\])?\}/i.test(zpl)) throw new Error('Mẫu tem lưu trên máy còn biến chưa điền.');
    const entry = {
      key: Date.now().toString(36) + Math.random().toString(36).slice(2, 8),
      templateId: t.id, defaultCode: t.defaultCode, version: t.version, wo: state.wo && state.wo.name,
      values: vals, copies: n, employeeCode: state.employee.code, printedAt: localIso(new Date()),
      printTarget: p.name + (p.detail ? ' · ' + p.detail : '') + ' · ' + p.dpi + ' dpi', uncertain: false, error: null
    };
    try {
      await printerConfig.send(offlineJob(setQuantity(zpl, n)));
    } catch (err) {
      if (!err.uncertain) throw new Error('Chưa in được: ' + err.message);
      entry.uncertain = true;
      entry.error = err.message;
    }
    const list = outboxRead();
    list.push(entry);
    outboxWrite(list);
    renderRecent(state.recent);
    return entry;
  }

  // n bản = 1 format + ^PQn (giống ZplQuantity.Set ở server): sửa format cuối, bỏ ^PQ có sẵn, thêm ^PQn,0,1,Y trước ^XZ
  function setQuantity(zpl, n) {
    const start = zpl.toUpperCase().lastIndexOf('^XA');
    if (start < 0) return zpl;
    const end = zpl.toUpperCase().indexOf('^XZ', start);
    const body = (end < 0 ? zpl.slice(start) : zpl.slice(start, end)).replace(/\^PQ[^\^~]*/gi, '') + '^PQ' + Math.max(n, 1) + ',0,1,Y';
    return zpl.slice(0, start) + body + (end < 0 ? '^XZ' : zpl.slice(end));
  }

  // ===== Tiến độ lô đang in (Server TCP, máy in POP dùng riêng) =====
  // Hỏi trạng thái máy in mỗi giây (~HS): đã in = n − số tem còn lại của lô. Xong = 2 lần liền không còn tem / format nào và không tạm dừng.
  // Dừng (~PP: dừng sau tem đang in) / Chạy tiếp (~PS) / Huỷ (server dừng, đếm, ~JA xoá bộ đệm, ghi log số đã in thật) -> In nốt phần còn lại.

  const job = { active: false, state: '', logId: null, total: 0, printed: 0, started: false, zeroPolls: 0, errors: 0, paused: false, problem: '', message: '', target: null, timer: null, cancelArmed: null, busy: false };

  function startJob(logId, total) {
    clearTimeout(job.timer);
    Object.assign(job, { active: true, state: 'running', logId: logId, total: total, printed: 0, started: false, zeroPolls: 0, errors: 0, paused: false, problem: '', message: '', target: printerConfig.config(), busy: false });
    el.job.innerHTML = ''; // thanh mới bắt đầu từ 0, không chạy lùi từ lô trước
    renderJob();
    updatePrintState();
    job.timer = setTimeout(pollJob, 1200);
  }

  async function pollJob() {
    if (!job.active) return;
    try {
      const r = await api('/printer/status', job.target, 6000);
      if (!r.success) throw new Error(r.error);
      job.errors = 0;
      job.message = '';
      job.paused = !!r.paused;
      job.problem = r.paperOut ? 'Hết giấy' : r.headUp ? 'Đang mở nắp đầu in' : r.ribbonOut ? 'Hết ribbon' : '';
      if (r.remaining > 0 || r.formats > 0) job.started = true;
      if (r.remaining > 0) job.printed = Math.max(job.total - r.remaining, job.printed);
      if (r.remaining === 0 && r.formats === 0 && !r.paused) {
        if (++job.zeroPolls >= 2) { job.printed = job.total; finishJob('done'); return; }
      } else job.zeroPolls = 0;
    } catch (err) {
      job.message = err.message;
      if (++job.errors >= 10) { finishJob('lost'); return; }
    }
    renderJob();
    job.timer = setTimeout(pollJob, 1000);
  }

  function finishJob(stateName) {
    clearTimeout(job.timer);
    job.active = false;
    job.state = stateName;
    renderJob();
    updatePrintState();
    loadRecent();
  }

  async function jobAction(action) {
    if (job.busy) return;
    if (action === 'close') { job.state = ''; renderJob(); return; }
    if (action === 'untrack') { finishJob('untracked'); return; }
    if (action === 'rest') {
      const rest = job.total - job.printed;
      job.state = '';
      renderJob();
      el.copies.value = Math.min(Math.max(rest, 1), MAX_COPIES);
      print();
      return;
    }
    // Huỷ: bấm 2 lần (lần 1 nút đổi chữ, 3 giây thì trở lại)
    if (action === 'cancel' && !job.cancelArmed) {
      job.cancelArmed = setTimeout(function () { job.cancelArmed = null; renderJob(); }, 3000);
      renderJob();
      return;
    }
    clearTimeout(job.cancelArmed);
    job.cancelArmed = null;
    job.busy = true;
    renderJob();
    try {
      if (action === 'cancel') {
        clearTimeout(job.timer);
        const r = await api('/log/' + job.logId + '/cancel', job.target, 20000);
        if (!r.success) throw new Error(r.error);
        job.printed = r.printed;
        job.busy = false;
        finishJob('cancelled');
        notyf.success('Đã huỷ: in ' + r.printed + '/' + r.copies);
        return;
      }
      const r = await api('/printer/' + action, job.target);
      if (!r.success) throw new Error(r.error);
      job.paused = action === 'pause';
    } catch (err) {
      notyf.error(err.message);
      if (action === 'cancel' && job.active) job.timer = setTimeout(pollJob, 1000);
    } finally {
      job.busy = false;
      renderJob();
    }
  }

  function renderJob() {
    if (!job.state) { el.job.classList.add('d-none'); el.job.innerHTML = ''; return; }
    el.job.classList.remove('d-none');
    const pct = job.total ? Math.round(job.printed * 100 / job.total) : 0;
    const rest = job.total - job.printed;
    let badge, bar = 'bg-primary';
    if (job.state === 'done') { badge = ['success', 'Xong']; bar = 'bg-success'; }
    else if (job.state === 'cancelled') { badge = ['danger', 'Đã huỷ']; bar = 'bg-danger'; }
    else if (job.state === 'lost') { badge = ['secondary', 'Không đọc được trạng thái']; bar = 'bg-secondary'; }
    else if (job.state === 'untracked') { badge = ['secondary', 'Đã bỏ theo dõi']; bar = 'bg-secondary'; }
    else if (job.paused) { badge = ['warning', 'Tạm dừng' + (job.problem ? ' · ' + job.problem : '')]; bar = 'bg-warning'; }
    else badge = ['info', job.started ? 'Đang in' : 'Đang chờ máy in'];
    const btn = function (action, cls, icon, text, disabled) {
      return '<button type="button" class="btn btn-sm ' + cls + '" data-job="' + action + '"' + (disabled || job.busy ? ' disabled' : '') + '>' +
        '<i class="icon-base ti ' + icon + ' me-1"></i>' + text + '</button>';
    };
    let buttons = '';
    if (job.active) {
      buttons = (job.paused ? btn('resume', 'btn-success', 'tabler-player-play', 'Chạy tiếp') : btn('pause', 'btn-warning', 'tabler-player-pause', 'Dừng')) +
        btn('cancel', job.cancelArmed ? 'btn-danger' : 'btn-label-danger', 'tabler-x', job.cancelArmed ? 'Bấm lần nữa để huỷ' : 'Huỷ') +
        btn('untrack', 'btn-text-secondary ms-auto', 'tabler-eye-off', 'Bỏ theo dõi');
    } else {
      if (job.state === 'cancelled' && rest > 0) buttons += btn('rest', 'btn-primary', 'tabler-printer', 'In nốt ' + rest + ' tem còn lại', !state.template);
      buttons += btn('close', 'btn-label-secondary ms-auto', 'tabler-x', 'Đóng');
    }
    // Khung dựng 1 lần, mỗi lần hỏi máy in chỉ đổi số / độ rộng: thanh tăng dần có hiệu ứng (transition width của Bootstrap, giống thanh box ở trạm)
    if (!el.job.firstChild) {
      el.job.innerHTML = '<div class="po-job">' +
        '<div class="d-flex justify-content-between align-items-center gap-2">' +
          '<span class="fw-medium text-heading po-job-count"></span><span class="badge po-job-badge"></span></div>' +
        '<div class="progress mt-2" style="height: 14px;"><div class="progress-bar po-job-bar" role="progressbar" style="width: 0%" aria-valuemin="0" aria-valuemax="100"></div></div>' +
        '<div class="small mt-1 po-job-msg"></div>' +
        '<div class="d-flex flex-wrap gap-2 mt-2 po-job-buttons"></div></div>';
    }
    const q = function (c) { return el.job.querySelector(c); };
    const running = job.active && !job.paused;
    q('.po-job-count').textContent = 'Đã in ' + job.printed + ' / ' + job.total;
    q('.po-job-badge').className = 'badge po-job-badge bg-label-' + badge[0];
    q('.po-job-badge').textContent = badge[1];
    const barEl = q('.po-job-bar');
    barEl.className = 'progress-bar po-job-bar ' + bar + (running ? ' progress-bar-striped progress-bar-animated' : '');
    // Lần đầu (0%) đợi 1 khung hình để trình duyệt thấy độ rộng cũ rồi mới chạy hiệu ứng
    requestAnimationFrame(function () { barEl.style.width = pct + '%'; });
    barEl.setAttribute('aria-valuenow', pct);
    const msg = job.message || (job.state === 'lost' ? 'Xem trực tiếp trên máy in.' : '');
    q('.po-job-msg').className = 'small mt-1 po-job-msg ' + (job.message ? 'text-danger' : 'text-muted') + (msg ? '' : ' d-none');
    q('.po-job-msg').textContent = msg;
    q('.po-job-buttons').innerHTML = buttons;
  }

  // Giờ địa phương yyyy-MM-ddTHH:mm:ss (server đọc như giờ của nó, không đổi múi giờ)
  function localIso(d) {
    const p = function (x) { return String(x).padStart(2, '0'); };
    return d.getFullYear() + '-' + p(d.getMonth() + 1) + '-' + p(d.getDate()) + 'T' + p(d.getHours()) + ':' + p(d.getMinutes()) + ':' + p(d.getSeconds());
  }

  // Kết quả api print / reprint: lỗi thì báo; HTTP trực tiếp / qua Node thì trình duyệt gửi rồi báo lại kết quả để ghi vào log
  async function deliver(res) {
    if (!res.success) {
      if (res.field === 'employee') changeEmployee();
      throw new Error(res.error);
    }
    const printed = res.printed || {};
    if (printed.agent) {
      // In lại chưa ghi log (không có logId): chỉ gửi, không báo kết quả
      try {
        await printerConfig.send(printed.agent);
        if (res.logId) await api('/log/' + res.logId + '/result', { ok: true });
      } catch (err) {
        if (res.logId) await api('/log/' + res.logId + '/result', { ok: false, error: err.message }).catch(function () { /* bỏ qua */ });
        throw new Error('Chưa in được: ' + err.message);
      }
    }
    return printed;
  }

  // ===== Đã in gần đây =====

  async function loadRecent() {
    if (!state.template || net.online === false) return;
    try {
      const res = await api('/recent?code=' + encodeURIComponent(state.template.defaultCode));
      renderRecent(res.recent || []);
    } catch (err) { /* không quan trọng */ }
  }

  // Chỉ xem (bỏ nút In lại, người dùng chốt 02/12/2026). Lần in lúc mất kết nối chưa gửi lên server hiện đầu bảng, nền cam
  function renderRecent(list) {
    state.recent = list;
    el.recentCode.textContent = state.template ? '· ' + state.template.defaultCode : '';
    const code = state.template && state.template.defaultCode;
    const local = code ? outboxRead().filter(function (e) { return e.defaultCode === code; }).reverse() : [];
    if (!list.length && !local.length) { el.recent.innerHTML = '<tr><td colspan="7" class="text-center text-muted py-3">Chưa có</td></tr>'; return; }
    el.recent.innerHTML = local.map(function (e) {
      const v = e.values || {};
      return '<tr class="po-unsynced" title="' + esc('In lúc mất kết nối · ' + e.printTarget + (e.error ? ' · ' + e.error : '')) + '">' +
        '<td class="text-nowrap">' + esc(formatTime(e.printedAt)) + '</td>' +
        '<td class="text-nowrap fw-medium">' + esc(v.PO || '—') + '</td>' +
        '<td class="text-nowrap">' + esc(v.WEEK_CODE || '—') + '</td>' +
        '<td class="text-end">' + esc(v.CP_QTY || '') + '</td>' +
        '<td class="text-end">' + esc(e.copies) + '</td>' +
        '<td class="text-nowrap">' + esc(e.employeeCode) + '</td>' +
        '<td><span class="badge bg-label-warning">' + (e.uncertain ? 'Không rõ đã in' : 'Chưa đồng bộ') + '</span></td></tr>';
    }).join('') + list.map(function (l) {
      const status = l.status === 'Printed' ? '<span class="badge bg-label-success">Đã in</span>'
        : l.status === 'Error' ? '<span class="badge bg-label-danger" title="' + esc(l.printError) + '">Lỗi</span>'
          : l.status === 'Cancelled' ? '<span class="badge bg-label-danger" title="' + esc(l.printError) + '">Đã huỷ</span>'
          : '<span class="badge bg-label-warning">Chờ kết quả</span>';
      return '<tr title="' + esc((l.woName || '') + (l.printTarget ? ' · ' + l.printTarget : '')) + '">' +
        '<td class="text-nowrap">' + esc(formatTime(l.printedAt)) + '</td>' +
        '<td class="text-nowrap fw-medium">' + esc(l.po || '—') + '</td>' +
        '<td class="text-nowrap">' + esc(l.dateCode || '—') + '</td>' +
        '<td class="text-end">' + esc(l.qty == null ? '' : l.qty) + '</td>' +
        '<td class="text-end">' + esc(l.copies) + '</td>' +
        '<td class="text-nowrap" title="' + esc(l.employeeName) + '">' + esc(l.employeeCode) + '</td>' +
        '<td>' + status + '</td></tr>';
    }).join('');
  }

  function formatTime(s) {
    const d = new Date(s);
    if (isNaN(d)) return s || '';
    const p = function (n) { return String(n).padStart(2, '0'); };
    return p(d.getHours()) + ':' + p(d.getMinutes()) + ' ' + p(d.getDate()) + '/' + p(d.getMonth() + 1);
  }

  // ===== Tiện ích =====

  function showResult(type, icon, title, detail) {
    el.result.innerHTML = '<div class="alert alert-' + type + ' mb-0 d-flex gap-2" role="' + (type === 'success' ? 'status' : 'alert') + '">' +
      '<i class="icon-base ti ' + icon + ' flex-shrink-0 mt-1"></i><div><div class="fw-medium">' + esc(title) + '</div>' +
      '<div class="small">' + esc(detail) + '</div></div></div>';
  }

  function clearResult() { el.result.innerHTML = ''; }

  function setBusy(btn, busy, html) {
    btn.disabled = busy;
    btn.innerHTML = busy ? '<span class="spinner-border spinner-border-sm me-1"></span>' + html : html;
  }

  function esc(s) {
    return String(s == null ? '' : s)
      .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;').replace(/'/g, '&#39;');
  }

  // ===== Sự kiện =====

  el.empForm.addEventListener('submit', confirmEmployee);
  el.empChange.addEventListener('click', changeEmployee);
  el.woForm.addEventListener('submit', openWo);
  el.woClear.addEventListener('click', clearWo);
  el.woLock.addEventListener('click', toggleWoLock);
  el.woForm.addEventListener('focusout', autoLockWo);
  el.tplQ.addEventListener('input', renderTemplates);
  el.tplLock.addEventListener('click', toggleTplLock);
  el.tplToggle.addEventListener('click', function () { showTemplateSearch(true); el.tplToggle.classList.add('d-none'); el.tplQ.focus(); });
  el.tpls.addEventListener('change', function (e) { if (e.target.name === 'po-tpl') loadContext(parseInt(e.target.value, 10)); });
  el.po.addEventListener('input', onPoInput);
  el.po.addEventListener('keydown', function (e) { if (e.key === 'Enter') { e.preventDefault(); el.po.blur(); } });
  if (!datePicker) el.date.addEventListener('change', onDateChange);
  el.poLock.addEventListener('click', function () { toggleLock('po'); });
  el.dateLock.addEventListener('click', function () { toggleLock('date'); });
  el.poGroup.addEventListener('focusout', function () { autoLock('po'); });
  el.dateGroup.addEventListener('focusout', function () { autoLock('date'); });
  el.vars.addEventListener('click', onLock);
  el.copiesMinus.addEventListener('click', function () { el.copies.value = Math.max(copies() - 1, 1); });
  el.copiesPlus.addEventListener('click', function () { el.copies.value = Math.min(copies() + 1, MAX_COPIES); });
  el.copies.addEventListener('change', function () { el.copies.value = copies(); });
  el.print.addEventListener('click', print);
  el.job.addEventListener('click', function (e) { const b = e.target.closest('[data-job]'); if (b) jobAction(b.dataset.job); });
  el.configOpen.addEventListener('click', printerConfig.open);

  // Còn lần in lúc mất kết nối chưa gửi: đóng tab / tải lại thì trình duyệt hỏi (server tắt thì trang không mở lại được), có kết nối thì gửi luôn
  window.addEventListener('beforeunload', function (e) {
    if (!outboxRead().length && net.online !== false) return;
    if (net.online !== false) syncOutbox(true);
    e.preventDefault();
    e.returnValue = '';
  });
  window.addEventListener('online', pingLoop);

  renderEmployee();
  renderPrinter();
  renderNetAlert();
  renderInputs();
  loadTemplates();
  pingLoop();
  (state.employee ? el.wo : el.emp).focus();
})();
