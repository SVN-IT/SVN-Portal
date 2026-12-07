/**
 * Pallet · Walter Inbox - /admin/walter-inbox (Features/WalterInboxAdmin). Chỉ đọc, trừ In lại 1 thùng (modal In lại, máy in dùng chung printer-config.js).
 * Danh sách pallet (Pallet ID, PO, mã SP, lot, số thùng / sức chứa, đang mở / đã chốt), tìm / lọc ở trình duyệt.
 * Chi tiết (modal): các thùng trên pallet (+ thùng in lỗi / huỷ: ID bỏ), số lần in lại, xuất CSV pallet.
 * Truy xuất: tìm thùng theo Lot / Carton ID / Pallet ID / PO trên mọi PO, xuất CSV kết quả (packing list).
 */
(function () {
  'use strict';

  const cfg = window.WalterInboxAdminPage;
  const $ = function (id) { return document.getElementById(id); };
  const el = {
    summary: $('wa-summary'), search: $('wa-search'), filter: $('wa-filter'), reload: $('wa-reload'), tbody: $('wa-tbody'),
    traceForm: $('wa-trace-form'), trace: $('wa-trace'), traceClear: $('wa-trace-clear'), traceCsv: $('wa-trace-csv'), traceResult: $('wa-trace-result'),
    traceMsg: $('wa-trace-msg'), traceSummary: $('wa-trace-summary'), traceTbody: $('wa-trace-tbody'), traceSize: $('wa-trace-page-size'),
    modal: $('wa-modal'), title: $('wa-modal-title'), detail: $('wa-detail'), csv: $('wa-csv'),
    cartonsBlock: $('wa-cartons-block'), cartonsTbody: $('wa-cartons-tbody'), cartonsSize: $('wa-cartons-page-size'), dropped: $('wa-dropped'),
    reprintModal: $('wa-reprint-modal'), reprintTitle: $('wa-reprint-title'), reprintBody: $('wa-reprint-body'), reprintResult: $('wa-reprint-result'),
    reprintCopies: $('wa-reprint-copies'), reprintGo: $('wa-reprint-go'), printerSummary: $('wa-printer-summary'), printerChange: $('wa-printer-change'),
    configModal: $('lp-config-modal')
  };
  const modal = new bootstrap.Modal(el.modal);
  const reprintModal = new bootstrap.Modal(el.reprintModal);
  const token = document.querySelector('input[name="__RequestVerificationToken"]').value;
  function post(url, body) { return api(url, body); }
  const state = { rows: [] };
  const SPINNER = '<div class="text-center py-5"><div class="spinner-border text-primary" role="status"></div></div>';

  async function api(url, body) {
    const res = await fetch(url, body === undefined ? { headers: { 'X-Requested-With': 'XMLHttpRequest' } } : {
      method: 'POST', body: JSON.stringify(body),
      headers: { 'Content-Type': 'application/json', 'X-Requested-With': 'XMLHttpRequest', 'RequestVerificationToken': token }
    });
    if (res.status === 401) {
      window.location.href = cfg.loginUrl + '?returnUrl=' + encodeURIComponent(window.location.pathname);
      throw new Error('Phiên đăng nhập đã hết hạn.');
    }
    if (!res.ok) throw new Error('Lỗi máy chủ (' + res.status + ').');
    return res.json();
  }

  // ===== Danh sách pallet =====

  async function loadList() {
    el.tbody.innerHTML = '<tr><td colspan="8" class="text-center py-5"><div class="spinner-border text-primary" role="status"></div></td></tr>';
    try {
      const res = await api(cfg.apiUrl);
      if (!res.success) throw new Error(res.error);
      state.rows = res.data;
      const open = state.rows.filter(function (r) { return r.open; }).length;
      const cartons = state.rows.reduce(function (a, r) { return a + r.cartons; }, 0);
      el.summary.textContent = state.rows.length + ' pallet · ' + open + ' đang mở · ' + cartons + ' thùng' + (res.limited ? ' (2000 pallet mới nhất)' : '');
      table.render(true);
    } catch (err) {
      el.tbody.innerHTML = '<tr><td colspan="8" class="text-center text-danger py-5">' + esc(err.message) + '</td></tr>';
    }
  }

  function filteredRows() {
    const q = el.search.value.trim().toLowerCase();
    const f = el.filter.value;
    return state.rows.filter(function (r) {
      if (f === 'open' && !r.open) return false;
      if (f === 'closed' && r.open) return false;
      if (!q) return true;
      return [r.palletId, r.po, r.defaultCode, r.woName].concat(r.lots || []).some(function (v) { return String(v || '').toLowerCase().indexOf(q) >= 0; });
    });
  }

  function fillHtml(cartons, capacity) {
    const pct = capacity ? Math.min(100, Math.round(cartons * 100 / capacity)) : 0;
    const color = cartons >= capacity ? 'bg-success' : cartons > 0 ? 'bg-primary' : 'bg-secondary';
    return '<div class="d-flex justify-content-between small mb-1"><span class="fw-medium text-heading">' + cartons + ' / ' + capacity + ' thùng</span><span class="text-muted">' + pct + '%</span></div>' +
      '<div class="progress wa-progress"><div class="progress-bar ' + color + '" style="width: ' + pct + '%"></div></div>';
  }

  function stateBadge(r) {
    if (r.open) return '<span class="badge bg-label-primary">Đang mở</span>';
    if (r.cartons === 0) return '<span class="badge bg-label-secondary" title="' + esc(r.closedBy || '') + '">Trống</span>';
    return '<span class="badge bg-label-success" title="' + esc((r.closedBy || '') + ' · ' + formatDate(r.closedAt)) + '">Đã chốt</span>';
  }

  function lotBadges(lots) {
    return lots && lots.length ? lots.map(function (l) { return '<span class="badge bg-label-secondary me-1">' + esc(l) + '</span>'; }).join('') : '<span class="text-muted">—</span>';
  }

  function rowHtml(r) {
    return '<tr>' +
      '<td><span class="wa-mono fw-medium text-heading">' + esc(r.palletId) + '</span><div class="mt-1">' + stateBadge(r) + '</div></td>' +
      '<td><span class="fw-medium text-heading">' + esc(r.po) + '</span>' + (r.woName ? '<div class="small text-muted">' + esc(r.woName) + '</div>' : '') + '</td>' +
      '<td class="wa-mono">' + esc(r.defaultCode) + '</td>' +
      '<td>' + lotBadges(r.lots) + '</td>' +
      '<td>' + fillHtml(r.cartons, r.capacity) + '<div class="small text-muted mt-1">' + r.pcs + ' pcs</div></td>' +
      '<td>' + esc(formatDate(r.createdAt)) + '<div class="small text-muted">' + esc(r.createdBy) + '</div></td>' +
      '<td>' + (r.lastPrintedAt ? esc(formatDate(r.lastPrintedAt)) : '<span class="text-muted">Chưa in</span>') + '</td>' +
      '<td class="text-center"><button type="button" class="btn btn-sm btn-icon btn-label-primary" data-action="view" data-id="' + r.id + '" aria-label="Xem pallet ' + esc(r.palletId) + '" title="Xem"><i class="icon-base ti tabler-eye"></i></button></td>' +
      '</tr>';
  }

  const table = ListTable({
    tbody: el.tbody, info: $('wa-info'), pagination: $('wa-pagination'), pageSize: $('wa-page-size'),
    colspan: 8, emptyText: 'Chưa có pallet nào (tạo ở lần In đầu của PO trên màn Walter Inbox)', rows: filteredRows, rowHtml: rowHtml,
    sortValue: {
      pallet: function (r) { return r.palletId; },
      po: function (r) { return r.po; },
      code: function (r) { return r.defaultCode; },
      cartons: function (r) { return r.cartons; },
      created: function (r) { return new Date(r.createdAt).getTime() || 0; },
      last: function (r) { return r.lastPrintedAt ? new Date(r.lastPrintedAt).getTime() : 0; }
    }
  });

  // ===== Chi tiết pallet =====

  const detail = { id: null, cartons: [] };

  async function openDetail(id) {
    detail.id = id;
    el.title.textContent = 'Pallet';
    el.detail.innerHTML = SPINNER;
    el.cartonsBlock.classList.add('d-none');
    el.dropped.innerHTML = '';
    el.csv.href = cfg.apiUrl + '/csv?id=' + id;
    cartonsTable.reset();
    modal.show();
    await loadDetail();
  }

  async function loadDetail() {
    try {
      const res = await api(cfg.apiUrl + '/' + detail.id);
      if (!res.success) throw new Error(res.error);
      renderDetail(res.pallet, res.rows);
    } catch (err) {
      el.detail.innerHTML = '<div class="alert alert-danger mb-0">' + esc(err.message) + '</div>';
    }
  }

  function renderDetail(p, rows) {
    // Số bản đã in: lần in gốc (đã in) + các lần in lại đã in
    const more = {}, cartons = [], dropped = [];
    rows.forEach(function (r) {
      if (r.reprintOfId) { if (r.status === 'Printed') (more[r.reprintOfId] = more[r.reprintOfId] || []).push(r.copies); return; }
      (r.status === 'Printed' || r.status === 'Pending' ? cartons : dropped).push(r);
    });
    cartons.forEach(function (c, i) {
      const list = more[c.id] || [];
      const first = c.status === 'Printed' ? c.copies : 0;
      c.no = i + 1;
      c.copiesInfo = { total: first + list.reduce(function (a, n) { return a + n; }, 0), first: first, reprints: list.length, reprintCopies: list };
    });
    const lots = {};
    cartons.forEach(function (c) { const k = c.lotCode || '—'; lots[k] = (lots[k] || 0) + 1; });
    const pcs = cartons.reduce(function (a, c) { return a + (c.qty || 0); }, 0);
    el.title.innerHTML = 'Pallet <span class="text-primary wa-mono">' + esc(p.palletId) + '</span> ' + stateBadge({ open: !p.closedAt, cartons: p.cartons, closedBy: p.closedBy, closedAt: p.closedAt });

    let html = '<dl class="wa-info mb-4">' +
      info('Số thùng', fillHtml(cartons.length, p.capacity)) +
      info('PO', esc(p.po)) +
      info('Mã sản phẩm', '<span class="wa-mono">' + esc(p.defaultCode) + '</span>') +
      info('Tổng pcs', pcs + ' pcs') +
      info('D/C thùng đầu', esc(p.dateCode)) +
      info('WO', esc(p.woName || '—')) +
      info('Tạo', esc(formatDate(p.createdAt)) + ' · ' + esc(p.createdBy)) +
      info('Chốt', p.closedAt ? esc(formatDate(p.closedAt)) + ' · ' + esc(p.closedBy || '') : '<span class="text-muted">Đang mở</span>') +
      '</dl>';

    const lotKeys = Object.keys(lots).sort();
    if (lotKeys.length) {
      html += '<h6 class="mb-2">Theo Lot</h6><div class="d-flex flex-wrap gap-2 mb-4">' + lotKeys.map(function (k) {
        return '<span class="badge bg-label-primary fs-6 fw-normal">Lot <b>' + esc(k) + '</b> · ' + lots[k] + ' thùng</span>';
      }).join('') + '</div>';
    }
    if (!cartons.length) html += '<h6 class="mb-2">Thùng trên pallet</h6><div class="text-muted small">Chưa có thùng nào.</div>';
    el.detail.innerHTML = html;
    detail.cartons = cartons;
    el.cartonsBlock.classList.toggle('d-none', !cartons.length);
    cartonsTable.render();

    // Thùng in lỗi / huỷ: ID đã bỏ (không cấp lại), chỉ để xem
    el.dropped.innerHTML = dropped.length
      ? '<details class="mt-4"><summary class="fw-medium">Thùng chưa in (' + dropped.length + ' ID in lỗi / huỷ, đã bỏ)</summary>' +
        '<div class="table-responsive mt-2"><table class="table table-sm mb-0"><thead><tr><th>Carton ID</th><th>Trạng thái</th><th>Lý do</th><th>NV</th><th>Giờ</th></tr></thead><tbody>' +
        dropped.map(function (r) {
          return '<tr><td class="wa-mono">' + esc(r.cartonId) + '</td><td>' + statusBadge(r.status) + '</td>' +
            '<td class="small">' + esc(r.printError || '') + '</td><td>' + esc(r.employeeCode) + '</td><td class="text-nowrap">' + esc(formatDate(r.printedAt)) + '</td></tr>';
        }).join('') + '</tbody></table></div></details>'
      : '';

    function info(label, value) { return '<div><dt>' + label + '</dt><dd>' + value + '</dd></div>'; }
  }

  const cartonsTable = ListTable({
    tbody: $('wa-cartons-tbody'), info: $('wa-cartons-info'), pagination: $('wa-cartons-pagination'), pageSize: $('wa-cartons-page-size'),
    colspan: 10, emptyText: 'Chưa có thùng nào.', rows: function () { return detail.cartons; },
    rowHtml: function (c) {
      return '<tr title="' + esc((c.printTarget || '') + (c.woName ? ' · ' + c.woName : '')) + '"><td>' + c.no + '</td>' +
        '<td class="wa-mono fw-medium">' + esc(c.cartonId) + '</td><td>' + esc(c.lotCode || '—') + '</td>' +
        '<td class="text-end">' + esc(c.qty == null ? '' : c.qty) + '</td><td>' + esc(c.dateCode || '') + '</td>' +
        '<td title="' + esc(c.employeeName || '') + '">' + esc(c.employeeCode) + '</td><td class="text-nowrap">' + esc(formatDate(c.printedAt)) + '</td>' +
        '<td class="text-center">' + copiesHtml(c.copiesInfo) + '</td><td>' + statusBadge(c.status) + '</td>' +
        '<td class="text-center">' + reprintButton(c) + '</td></tr>';
    },
    sortValue: {
      carton: function (r) { return r.cartonId || ''; },
      lot: function (r) { return r.lotCode || ''; },
      printed: function (r) { return new Date(r.printedAt).getTime() || 0; }
    }
  });

  function statusBadge(s) {
    return s === 'Printed' ? '<span class="badge bg-label-success">Đã in</span>'
      : s === 'Pending' ? '<span class="badge bg-label-warning">Chờ kết quả</span>'
        : s === 'Error' ? '<span class="badge bg-label-danger">Lỗi</span>'
          : s === 'Cancelled' ? '<span class="badge bg-label-secondary">Huỷ</span>' : esc(s);
  }

  // Ô "Bản đã in": tổng số tem đã ra, rê chuột xem lần đầu + từng lần in lại
  function copiesTip(c) {
    if (!c) return '';
    return 'Lần đầu ' + c.first + ' bản' + (c.reprints ? ' · In lại ' + c.reprints + ' lần (' + c.reprintCopies.join(' + ') + ' bản)' : ' · chưa in lại');
  }
  function copiesHtml(c) {
    if (!c) return '';
    return '<span class="badge ' + (c.reprints ? 'bg-label-info' : 'bg-label-secondary') + '" title="' + esc(copiesTip(c)) + '">' + c.total + '</span>' +
      (c.reprints ? '<div class="small text-muted">in lại ' + c.reprints + '</div>' : '');
  }

  function reprintButton(r) {
    return '<button type="button" class="btn btn-sm btn-icon btn-label-primary" data-reprint="' + r.id + '" title="In lại ' + esc(r.cartonId) + '" aria-label="In lại ' + esc(r.cartonId) + '">' +
      '<i class="icon-base ti tabler-printer"></i></button>';
  }

  // ===== Truy xuất =====

  const traced = { q: '', rows: [] };

  async function trace(ev) {
    if (ev) ev.preventDefault();
    const q = el.trace.value.trim();
    if (!q) { el.trace.focus(); return; }
    const same = q === traced.q;
    el.traceClear.classList.remove('d-none');
    el.traceCsv.classList.add('d-none');
    if (!same) { el.traceResult.classList.add('d-none'); traceMessage(SPINNER); }
    try {
      const res = await api(cfg.apiUrl + '/search?q=' + encodeURIComponent(q));
      if (!res.success) throw new Error(res.error);
      const rows = res.rows || [];
      traced.q = q;
      traced.rows = rows;
      if (!rows.length) {
        el.traceResult.classList.add('d-none');
        traceMessage('<div class="text-muted text-center py-3">Không tìm thấy thùng nào có Lot / Carton ID / Pallet ID / PO chứa "' + esc(q) + '"</div>');
        return;
      }
      traceMessage('');
      el.traceCsv.href = cfg.apiUrl + '/csv?q=' + encodeURIComponent(q);
      el.traceCsv.classList.remove('d-none');
      const pos = {}, pallets = {}, lots = {};
      let pcs = 0, copies = 0;
      rows.forEach(function (r) { pos[r.po] = true; pallets[r.palletId] = true; if (r.lotCode) lots[r.lotCode] = true; pcs += r.qty || 0; copies += r.copies ? r.copies.total : 0; });
      el.traceSummary.innerHTML = '<b>' + rows.length + '</b> thùng · <b>' + pcs + '</b> pcs · <b>' + Object.keys(pallets).length + '</b> pallet · <b>' + Object.keys(pos).length + '</b> PO · <b>' + copies + '</b> tem đã in' +
        (Object.keys(lots).length ? ' · Lot ' + esc(Object.keys(lots).sort().join(', ')) : '') +
        (res.limited ? ' <span class="text-warning">(chỉ hiện ' + rows.length + ' thùng đầu, CSV có đủ)</span>' : '');
      el.traceResult.classList.remove('d-none');
      if (same) traceTable.render(); else { traceTable.reset(); traceTable.render(true); }
    } catch (err) {
      el.traceResult.classList.add('d-none');
      traceMessage('<div class="alert alert-danger mb-0">' + esc(err.message) + '</div>');
    }
  }

  function traceMessage(html) {
    el.traceMsg.innerHTML = html;
    el.traceMsg.classList.toggle('d-none', !html);
  }

  const traceTable = ListTable({
    tbody: el.traceTbody, info: $('wa-trace-info'), pagination: $('wa-trace-pagination'), pageSize: $('wa-trace-page-size'),
    colspan: 11, emptyText: 'Không có thùng nào.', rows: function () { return traced.rows; },
    rowHtml: function (r) {
      const q = traced.q;
      return '<tr><td>' + hl(r.po, q) + '</td><td class="wa-mono">' + esc(r.defaultCode) + '</td>' +
        '<td><button type="button" class="btn btn-sm btn-text-primary px-1 wa-mono" data-open-pallet="' + r.labelPalletId + '" title="Mở pallet">' + hl(r.palletId, q) + '</button></td>' +
        '<td class="wa-mono fw-medium">' + hl(r.cartonId, q) + '</td><td>' + hl(r.lotCode || '—', q) + '</td><td class="text-end">' + esc(r.qty == null ? '' : r.qty) + '</td>' +
        '<td>' + esc(r.dateCode || '') + '</td><td title="' + esc(r.employeeName || '') + '">' + esc(r.employeeCode) + '</td><td class="text-nowrap">' + esc(formatDate(r.printedAt)) + '</td>' +
        '<td class="text-center">' + copiesHtml(r.copies) + '</td><td class="text-center">' + reprintButton(r) + '</td></tr>';
    },
    sortValue: {
      po: function (r) { return r.po || ''; },
      code: function (r) { return r.defaultCode || ''; },
      pallet: function (r) { return r.palletId || ''; },
      carton: function (r) { return r.cartonId || ''; },
      lot: function (r) { return r.lotCode || ''; },
      qty: function (r) { return r.qty || 0; },
      printed: function (r) { return new Date(r.printedAt).getTime() || 0; },
      copies: function (r) { return r.copies ? r.copies.total : 0; }
    }
  });
  el.traceSize.value = '50';
  el.cartonsSize.value = '50';

  function clearTrace() {
    el.trace.value = '';
    traced.q = '';
    traced.rows = [];
    el.traceResult.classList.add('d-none');
    traceMessage('');
    el.traceClear.classList.add('d-none');
    el.traceCsv.classList.add('d-none');
    el.trace.focus();
  }

  // ===== In lại =====
  // Modal In lại: hình tem (mẫu hiện tại + giá trị đã lưu), số bản đã in, cảnh báo mẫu đã sửa sau lần in.
  // Máy in = cấu hình đang dùng của trình duyệt (chung /walter-inbox), Đổi cấu hình = lưu luôn (người dùng chốt 04/12/2026).
  // Bootstrap không chồng modal: mở từ chi tiết pallet thì ẩn chi tiết, đóng In lại thì mở lại chi tiết (tải lại số bản);
  // Đổi cấu hình thì ẩn In lại, đóng modal máy in thì mở lại In lại.

  const rp = { id: null, busy: false, ok: false, fromDetail: false, toConfig: false, printed: false };

  const printerConfig = window.ToastPrinterConfig.create({
    printers: cfg.printers,
    agentUrl: cfg.agentUrl,
    testConnection: function (body) { return post(cfg.apiUrl + '/test-connection', body); },
    notifyError: function (m) { reprintResult('danger', m); },
    onSave: function () { renderPrinter(); }
  });

  function renderPrinter() {
    el.printerSummary.innerHTML = printerConfig.summaryHtml();
    updateReprint();
  }

  function updateReprint() {
    el.reprintGo.disabled = rp.busy || !rp.ok || !printerConfig.current();
  }

  async function openReprint(id) {
    rp.id = id;
    rp.ok = false;
    rp.printed = false;
    rp.fromDetail = el.modal.classList.contains('show');
    el.reprintCopies.value = 1;
    el.reprintBody.innerHTML = SPINNER;
    reprintResult(null);
    renderPrinter();
    if (rp.fromDetail) { el.modal.addEventListener('hidden.bs.modal', function () { reprintModal.show(); }, { once: true }); modal.hide(); }
    else reprintModal.show();
    await loadReprint();
  }

  async function loadReprint() {
    try {
      const res = await api(cfg.apiUrl + '/log/' + rp.id + '/reprint');
      if (!res.success) throw new Error(res.error);
      const r = res.row, c = res.copies;
      let html = '<div class="d-flex flex-wrap gap-3 align-items-start">' +
        '<dl class="wa-info flex-grow-1 mb-0">' +
        info('Carton ID', '<span class="wa-mono">' + esc(r.cartonId) + '</span>') +
        info('Pallet ID', '<span class="wa-mono">' + esc(r.palletId) + '</span>') +
        info('Lot', esc(r.lotCode || '—')) +
        info('PO', esc(r.po || '—')) +
        info('QTY', esc(r.qty == null ? '—' : r.qty)) +
        info('D/C', esc(r.dateCode || '—')) +
        info('In lần đầu', esc(formatDate(r.printedAt)) + ' · ' + esc(r.employeeCode)) +
        info('Bản đã in', '<b>' + c.total + '</b> <span class="text-muted small">(' + esc(copiesTip(c)) + ')</span>') +
        '</dl></div>';
      html += historyHtml(res.history || []);
      if (res.templateChanged) {
        html += '<div class="alert alert-warning mt-3 mb-0"><i class="icon-base ti tabler-alert-triangle me-1"></i>Mẫu tem đã sửa ' + esc(formatDate(res.templateUpdatedAt)) +
          ' sau lần in: in lại sẽ theo <b>bố cục mới</b>, dữ liệu giữ nguyên (cùng Carton ID, Pallet ID, QTY…).</div>';
      }
      if (res.error) {
        html += '<div class="alert alert-danger mt-3 mb-0">' + esc(res.error) + '</div>';
      } else if (res.preview && res.preview.success) {
        html += '<div class="text-center mt-3">' + res.preview.images.map(function (b64, i) {
          return '<img class="wa-label-img" src="data:image/png;base64,' + b64 + '" alt="Hình tem ' + (i + 1) + '" />';
        }).join('') + '</div>';
      } else {
        html += '<div class="text-muted small mt-3">Không vẽ được hình tem' + (res.preview && res.preview.error ? ': ' + esc(res.preview.error) : '') + ' (vẫn in được).</div>';
      }
      el.reprintTitle.innerHTML = 'In lại tem carton <span class="text-primary wa-mono">' + esc(r.cartonId) + '</span>';
      el.reprintBody.innerHTML = html;
      rp.ok = !res.error;
    } catch (err) {
      el.reprintBody.innerHTML = '<div class="alert alert-danger mb-0">' + esc(err.message) + '</div>';
    }
    updateReprint();

    function info(label, value) { return '<div><dt>' + label + '</dt><dd>' + value + '</dd></div>'; }
  }

  // Lịch sử in của thùng: lần đầu + từng lần in lại (kể cả lỗi), cũ trước; dòng mới nhất tô nhẹ
  function historyHtml(list) {
    if (!list.length) return '';
    return '<h6 class="mt-4 mb-2">Lịch sử in <span class="text-muted small fw-normal">(' + list.length + ' lần)</span></h6>' +
      '<div class="table-responsive"><table class="table table-sm mb-0"><thead class="table-light"><tr><th style="width: 40px;">#</th><th>Loại</th><th>Giờ</th><th>Người in</th>' +
      '<th class="text-end">Bản</th><th>Máy in</th><th>Trạng thái</th></tr></thead><tbody>' +
      list.map(function (h, i) {
        const name = h.employeeName && h.employeeName !== h.employeeCode ? ' · ' + h.employeeName : '';
        return '<tr' + (i === list.length - 1 && list.length > 1 ? ' class="table-active"' : '') + '><td>' + (i + 1) + '</td>' +
          '<td>' + (h.reprintOfId ? '<i class="icon-base ti tabler-repeat me-1"></i>In lại' : 'Lần đầu') + '</td>' +
          '<td class="text-nowrap">' + esc(formatDate(h.printedAt)) + '</td>' +
          '<td>' + esc(h.employeeCode) + '<span class="text-muted">' + esc(name) + '</span></td>' +
          '<td class="text-end">' + h.copies + '</td>' +
          '<td class="small">' + esc(h.printTarget || '—') + '</td>' +
          '<td>' + statusBadge(h.status) + (h.printError ? '<div class="small text-danger">' + esc(h.printError) + '</div>' : '') + '</td></tr>';
      }).join('') + '</tbody></table></div>';
  }

  function reprintResult(type, msg) {
    el.reprintResult.classList.toggle('d-none', !type);
    el.reprintResult.innerHTML = type ? '<div class="alert alert-' + type + ' mb-0">' + esc(msg) + '</div>' : '';
  }

  function copiesValue() {
    const n = parseInt(el.reprintCopies.value, 10);
    return Math.min(Math.max(isNaN(n) ? 1 : n, 1), 10);
  }

  async function doReprint() {
    if (rp.busy || !rp.ok) return;
    if (!printerConfig.current()) { reprintResult('danger', 'Chưa chọn máy in.'); return; }
    const n = copiesValue();
    el.reprintCopies.value = n;
    rp.busy = true;
    updateReprint();
    reprintResult('secondary', 'Đang gửi lệnh in...');
    try {
      const res = await post(cfg.apiUrl + '/log/' + rp.id + '/reprint', { copies: n, printer: printerConfig.config() });
      if (!res.success) throw new Error(res.error);
      const printed = res.printed || {};
      if (printed.agent) {
        // HTTP trực tiếp / qua Node: trình duyệt gửi, báo lại kết quả để ghi log
        try {
          await printerConfig.send(printed.agent);
          await post(cfg.apiUrl + '/log/result', { ids: res.logIds || [], ok: true });
        } catch (err) {
          await post(cfg.apiUrl + '/log/result', { ids: res.logIds || [], ok: false, error: err.message }).catch(function () { /* bỏ qua */ });
          throw new Error((err.uncertain ? 'Không rõ đã in (xem máy in, chưa ra thì In lại): ' : 'Chưa in được: ') + err.message);
        }
      }
      rp.printed = true;
      reprintResult('success', 'Đã in lại ' + n + ' bản · ' + ((res.cartonIds || [])[0] || '') + ' · ' + (printed.target || printed.printerName || '') + ' · ' + new Date().toLocaleTimeString('vi-VN'));
      await loadReprint();
    } catch (err) {
      reprintResult('danger', 'Không in lại được: ' + err.message);
    } finally {
      rp.busy = false;
      updateReprint();
    }
  }

  function changePrinter() {
    rp.toConfig = true;
    reprintModal.hide();
  }

  // Tô đậm phần khớp (escape trước khi bọc <mark>)
  function hl(text, q) {
    const s = String(text || ''), i = s.toLowerCase().indexOf(q.toLowerCase());
    if (i < 0) return esc(s);
    return esc(s.slice(0, i)) + '<mark class="px-0">' + esc(s.slice(i, i + q.length)) + '</mark>' + esc(s.slice(i + q.length));
  }

  // ===== Tiện ích =====

  function formatDate(s) {
    const d = new Date(s);
    if (!s || isNaN(d)) return s || '';
    const p = function (n) { return String(n).padStart(2, '0'); };
    return p(d.getHours()) + ':' + p(d.getMinutes()) + ' ' + p(d.getDate()) + '/' + p(d.getMonth() + 1) + '/' + d.getFullYear();
  }

  function esc(s) {
    return String(s == null ? '' : s)
      .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;').replace(/'/g, '&#39;');
  }

  // ===== Sự kiện =====

  el.search.addEventListener('input', function () { table.render(true); });
  el.filter.addEventListener('change', function () { table.render(true); });
  el.reload.addEventListener('click', function () { el.search.value = ''; el.filter.value = ''; table.reset(); loadList(); });
  el.tbody.addEventListener('click', function (e) { const b = e.target.closest('[data-action="view"]'); if (b) openDetail(parseInt(b.dataset.id, 10)); });
  window.ToastRowClick.button(el.tbody, '[data-action="view"]');
  el.traceForm.addEventListener('submit', trace);
  el.traceClear.addEventListener('click', clearTrace);
  el.traceResult.addEventListener('click', function (e) {
    const r = e.target.closest('[data-reprint]');
    if (r) { openReprint(parseInt(r.dataset.reprint, 10)); return; }
    const b = e.target.closest('[data-open-pallet]');
    if (b) openDetail(parseInt(b.dataset.openPallet, 10));
  });
  el.cartonsTbody.addEventListener('click', function (e) { const r = e.target.closest('[data-reprint]'); if (r) openReprint(parseInt(r.dataset.reprint, 10)); });
  el.reprintGo.addEventListener('click', doReprint);
  el.printerChange.addEventListener('click', changePrinter);
  el.reprintModal.addEventListener('click', function (e) {
    const b = e.target.closest('[data-copies]');
    if (b) el.reprintCopies.value = Math.min(Math.max(copiesValue() + parseInt(b.dataset.copies, 10), 1), 10);
  });
  // Đóng In lại: sang modal máy in (Đổi cấu hình), về chi tiết pallet (mở từ đó), cập nhật số bản ở Truy xuất nếu vừa in
  el.reprintModal.addEventListener('hidden.bs.modal', function () {
    if (rp.toConfig) { rp.toConfig = false; printerConfig.open(); return; }
    if (rp.printed && traced.q) trace();
    rp.id = null;
    if (rp.fromDetail) { rp.fromDetail = false; modal.show(); loadDetail(); }
  });
  el.configModal.addEventListener('hidden.bs.modal', function () { if (rp.id != null && !el.reprintModal.classList.contains('show')) { renderPrinter(); reprintModal.show(); } });

  loadList();
})();
