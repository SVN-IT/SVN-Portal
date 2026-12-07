/**
 * Trang chủ admin /admin: sản lượng theo ngày sản xuất / ca (HomeController api/dashboard, DashboardService).
 * Lọc dự án / tìm / chỉ Toast / chỉ dòng lệch ở trình duyệt; ô tổng tính theo các dòng đang lọc; tự tải lại 30 giây (giữ lọc, trang, sắp xếp).
 */
(function () {
  'use strict';

  const cfg = window.DashboardPage;
  const AUTO_MS = 30000;
  const PREF_KEY = 'toast.admin.dashboard';
  const $ = function (id) { return document.getElementById(id); };
  const el = {
    status: $('db-status'), date: $('db-date'), shift: $('db-shift'), auto: $('db-auto'), warnings: $('db-warnings'), tbody: $('db-tbody'),
    search: $('db-search'), project: $('db-project'), onlyToast: $('db-only-toast'), onlyGap: $('db-only-gap')
  };
  const state = { date: null, shift: false, rows: [], loading: false, timer: null };

  // ===== Ngày =====

  function iso(d) {
    const pad = function (n) { return String(n).padStart(2, '0'); };
    return d.getFullYear() + '-' + pad(d.getMonth() + 1) + '-' + pad(d.getDate());
  }

  function shift(days) {
    const d = new Date(state.date + 'T00:00:00');
    d.setDate(d.getDate() + days);
    picker.setDate(iso(d), false);
    state.date = iso(d);
    load();
  }

  const picker = flatpickr(el.date, {
    dateFormat: 'Y-m-d', altInput: true, altFormat: 'd/m/Y', allowInput: true, disableMobile: true,
    onChange: function (dates) {
      if (!dates.length) return;
      state.date = iso(dates[0]);
      load();
    }
  });

  // ===== Tải dữ liệu =====

  async function load(silent) {
    if (state.loading) return;
    state.loading = true;
    if (!silent) el.status.textContent = 'Đang tải...';
    try {
      const q = new URLSearchParams();
      if (state.date) q.set('date', state.date);
      if (el.shift.value) q.set('shift', el.shift.value);
      const res = await fetch(cfg.apiUrl + '?' + q.toString(), { headers: { 'X-Requested-With': 'XMLHttpRequest' } });
      if (res.status === 401) {
        window.location.href = cfg.loginUrl + '?returnUrl=' + encodeURIComponent(window.location.pathname);
        return;
      }
      if (!res.ok) throw new Error('Lỗi máy chủ (' + res.status + ').');
      const data = await res.json();
      if (!data.success) throw new Error(data.error);
      if (!state.date) { state.date = data.date; picker.setDate(data.date, false); }
      state.shift = !!data.shift;
      state.rows = data.rows.map(enrich);
      fillProjects();
      fillShifts(data.shifts);
      el.warnings.classList.toggle('d-none', !data.warnings.length);
      el.warnings.innerHTML = data.warnings.map(esc).join('<br>');
      el.status.textContent = (data.shift ? 'Ca ' + data.shift + ' · ' : '') + range(data.from, data.to) +
        (data.date === data.today ? ' · hôm nay' : '') + ' · cập nhật ' + data.loadedAt;
      render();
    } catch (err) {
      el.status.textContent = '';
      if (!silent || !state.rows.length) {
        el.tbody.innerHTML = '<tr><td colspan="11" class="text-center text-danger py-5">' + esc(err.message) + '</td></tr>';
      } else {
        el.status.textContent = 'Tải lại lỗi: ' + err.message;
      }
    } finally {
      state.loading = false;
    }
  }

  // Lệch: Log − Dash chỉ tính khi dòng có log (dự án lấy Dashboard từ lệnh done Viindoo không có log), In − Log chỉ sản phẩm Toast
  // Chọn ca: Kế hoạch / Dashboard vẫn cả ngày nên không so Log − Dash
  function enrich(r) {
    r.gapLogDash = !state.shift && (r.logCount > 0 || r.isToast) ? r.logQty - r.dashQty : null;
    r.gapPrintLog = r.printQty != null ? r.printQty - r.logQty : null;
    r.hasGap = (r.gapLogDash != null && Math.round(r.gapLogDash) !== 0) || (r.gapPrintLog != null && Math.round(r.gapPrintLog) !== 0) || r.notPrinted > 0;
    r.progress = r.target > 0 ? r.dashQty / r.target * 100 : -1;
    r.text = [r.project, r.operation, r.defaultCode].concat(r.wos).join(' ').toLowerCase();
    return r;
  }

  function fillProjects() {
    const current = el.project.value || saved.project || '';
    const names = Array.from(new Set(state.rows.map(function (r) { return r.project; }))).sort();
    if (current && !names.includes(current)) names.push(current);
    el.project.innerHTML = '<option value="">Tất cả dự án</option>' +
      names.map(function (n) { return '<option value="' + esc(n) + '">' + esc(n) + '</option>'; }).join('');
    el.project.value = current;
  }

  function fillShifts(shifts) {
    const current = el.shift.value;
    el.shift.innerHTML = '<option value="">Cả ngày</option>' + (shifts || []).map(function (w) {
      return '<option value="' + esc(w.name) + '">Ca ' + esc(w.name) + ' (' + w.from + '–' + w.to + ')</option>';
    }).join('');
    el.shift.value = current;
    el.shift.classList.toggle('d-none', !(shifts || []).length);
  }

  // "08:00 27/11 → 08:00 28/11"
  function range(from, to) {
    const f = function (s) { return s.substr(11, 5) + ' ' + s.substr(8, 2) + '/' + s.substr(5, 2); };
    return f(from) + ' → ' + f(to);
  }

  // ===== Bảng =====

  function filteredRows() {
    const q = el.search.value.trim().toLowerCase();
    const project = el.project.value;
    return state.rows.filter(function (r) {
      return (!q || r.text.includes(q)) && (!project || r.project === project) &&
        (!el.onlyToast.checked || r.isToast) && (!el.onlyGap.checked || r.hasGap);
    });
  }

  const table = ListTable({
    tbody: el.tbody, info: $('db-info'), pagination: $('db-pagination'), pageSize: $('db-page-size'),
    colspan: 11, emptyText: 'Không có số liệu trong ngày này', rows: filteredRows, rowHtml: rowHtml,
    sortValue: {
      project: function (r) { return r.project.toLowerCase(); },
      operation: function (r) { return (r.operation || r.defaultCode || '').toLowerCase(); },
      target: function (r) { return r.target; },
      dash: function (r) { return r.dashQty; },
      progress: function (r) { return r.progress; },
      log: function (r) { return r.logQty; },
      print: function (r) { return r.printQty == null ? -1 : r.printQty; }
    }
  });

  function render(firstPage) {
    table.render(firstPage);
    renderKpis(filteredRows());
  }

  function rowHtml(r) {
    const name = r.operation
      ? '<div class="fw-medium text-heading">' + esc(r.operation) + '</div>' + (r.defaultCode ? '<div class="small text-muted">' + esc(r.defaultCode) + '</div>' : '')
      : '<div class="fw-medium text-heading">' + esc(r.defaultCode || 'Product ' + r.productIds.join(', ')) + '</div><div class="small text-warning">Chưa có trong ProductMapping</div>';
    const wos = r.wos.length ? r.wos.map(function (w) { return '<div class="db-wo">' + esc(w) + '</div>'; }).join('') : '<span class="text-muted">—</span>';
    const print = r.printQty == null ? '<span class="text-muted">—</span>'
      : num(r.printQty) + ' <span class="text-muted small">· ' + r.printBoxes + ' box</span>' +
        (r.notPrinted > 0 ? '<div class="small text-danger">' + r.notPrinted + ' box chưa in được</div>' : '');
    return '<tr>' +
      '<td>' + (r.isToast ? '<span class="badge bg-label-primary">' + esc(r.project) + '</span>' : esc(r.project)) + '</td>' +
      '<td>' + name + '</td>' +
      '<td>' + wos + '</td>' +
      '<td class="text-end">' + (r.target ? num(r.target) : '<span class="text-muted">—</span>') + '</td>' +
      '<td class="text-end fw-medium">' + num(r.dashQty) + '</td>' +
      '<td>' + progress(r.progress) + '</td>' +
      '<td class="text-end">' + num(r.logQty) + (r.logCount ? ' <span class="text-muted small">(' + r.logCount + ')</span>' : '') + '</td>' +
      '<td class="text-end">' + print + '</td>' +
      '<td class="text-end">' + viindoo(r) + '</td>' +
      '<td class="text-end">' + gap(r.gapLogDash) + '</td>' +
      '<td class="text-end">' + gap(r.gapPrintLog) + '</td>' +
      '</tr>';
  }

  // Mốc màu giống dashboard Twist: < 30 % đỏ, < 70 % cam, < 100 % xanh dương, đủ xanh lá
  function progress(pct) {
    if (pct < 0) return '<span class="text-muted">—</span>';
    const color = pct >= 100 ? 'success' : pct >= 70 ? 'primary' : pct >= 30 ? 'warning' : 'danger';
    return '<div class="d-flex align-items-center gap-2"><div class="progress db-progress flex-grow-1">' +
      '<div class="progress-bar bg-' + color + '" style="width:' + Math.min(pct, 100) + '%"></div></div>' +
      '<span class="small fw-medium text-' + color + '" style="min-width: 42px;">' + Math.round(pct) + '%</span></div>';
  }

  function viindoo(r) {
    if (r.viindooQty == null) return '<span class="text-muted">—</span>';
    return num(r.viindooQty) + (r.pendingSessions > 0
      ? '<div class="small text-warning" title="Phiên đã kết thúc, KQSX chưa lên Viindoo (Chờ đẩy / Chưa nhập / Lỗi / Lệch)">chưa đẩy ' +
        num(r.pendingPcs) + ' · ' + r.pendingSessions + ' phiên</div>'
      : '');
  }

  function gap(v) {
    if (v == null) return '<span class="text-muted">—</span>';
    const n = Math.round(v);
    if (n === 0) return '<span class="text-muted">0</span>';
    return '<span class="badge ' + (n > 0 ? 'bg-label-warning' : 'bg-label-danger') + '">' + (n > 0 ? '+' : '') + num(n) + '</span>';
  }

  function renderKpis(rows) {
    const sum = function (f) { return rows.reduce(function (s, r) { return s + (f(r) || 0); }, 0); };
    const target = sum(function (r) { return r.target; }), dash = sum(function (r) { return r.dashQty; });
    const toast = rows.filter(function (r) { return r.isToast; });
    setKpi('target', num(target), rows.filter(function (r) { return r.target > 0; }).length + ' Operation có kế hoạch');
    setKpi('dash', num(dash), target > 0 ? Math.round(dash / target * 100) + '% kế hoạch' : '');
    setKpi('log', num(sum(function (r) { return r.logQty; })), sum(function (r) { return r.logCount; }) + ' dòng log');
    const notPrinted = sum(function (r) { return r.notPrinted; });
    setKpi('print', num(sum(function (r) { return r.printQty; })), sum(function (r) { return r.printBoxes; }) + ' box' + (notPrinted ? ' · ' + notPrinted + ' chưa in' : ''));
    const pending = sum(function (r) { return r.pendingSessions; });
    setKpi('viindoo', num(sum(function (r) { return r.viindooQty; })),
      pending ? 'chưa đẩy ' + num(sum(function (r) { return r.pendingPcs; })) + ' pcs · ' + pending + ' phiên' : toast.length + ' dòng Toast');
    const gaps = rows.filter(function (r) { return r.hasGap; }).length;
    setKpi('gap', gaps, rows.length + ' dòng đang xem');
    $('db-kpi-gap').className = 'mb-0' + (gaps ? ' text-danger' : '');
  }

  function setKpi(id, value, sub) {
    $('db-kpi-' + id).textContent = value;
    $('db-kpi-' + id + '-sub').textContent = sub || ' ';
  }

  // ===== Tiện ích =====

  function num(v) { return Math.round(v || 0).toLocaleString('vi-VN'); }

  function esc(s) {
    return String(s == null ? '' : s)
      .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;').replace(/'/g, '&#39;');
  }

  // Nhớ lọc dự án / chỉ Toast / tự tải lại trên trình duyệt này (không lưu được thì thôi)
  let saved = {};
  try { saved = JSON.parse(localStorage.getItem(PREF_KEY) || '{}') || {}; } catch (e) { saved = {}; }
  el.onlyToast.checked = !!saved.onlyToast;
  if (saved.auto === false) el.auto.checked = false;

  function savePrefs() {
    try {
      localStorage.setItem(PREF_KEY, JSON.stringify({ project: el.project.value, onlyToast: el.onlyToast.checked, auto: el.auto.checked }));
    } catch (e) { /* bỏ qua */ }
  }

  function schedule() {
    clearInterval(state.timer);
    if (el.auto.checked) state.timer = setInterval(function () { if (!document.hidden) load(true); }, AUTO_MS);
  }

  // ===== Sự kiện =====

  el.search.addEventListener('input', function () { render(true); });
  [el.project, el.onlyToast, el.onlyGap].forEach(function (x) {
    x.addEventListener('change', function () { savePrefs(); render(true); });
  });
  el.auto.addEventListener('change', function () { savePrefs(); schedule(); });
  el.shift.addEventListener('change', function () { load(); });
  $('db-prev').addEventListener('click', function () { shift(-1); });
  $('db-next').addEventListener('click', function () { shift(1); });
  $('db-today').addEventListener('click', function () {
    state.date = null;
    load();
  });
  $('db-reload').addEventListener('click', function () {
    el.search.value = '';
    el.project.value = '';
    el.onlyToast.checked = false;
    el.onlyGap.checked = false;
    el.shift.value = '';
    saved = {};
    savePrefs();
    table.reset();
    load();
  });

  schedule();
  load();
})();
