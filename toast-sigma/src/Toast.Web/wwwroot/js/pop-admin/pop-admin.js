/**
 * PO · POP - /admin/pop (Features/PopAdmin), giống /admin/walter-inbox. Chỉ xem, trừ In lại (modal In lại, máy in dùng chung printer-config.js).
 * Danh sách PO + mã SP (tem đã in thật, pcs, mã tuần, in đầu / cuối), tìm / lọc ở trình duyệt.
 * Chi tiết (modal): các lần in của PO (kể cả lỗi / huỷ), tem in lại, nút In lại.
 * Truy xuất: lần in theo PO / mã tuần / mã SP / WO / mã NV.
 */
(function () {
  'use strict';

  const cfg = window.PopAdminPage;
  const MAX = cfg.maxCopies || 200;
  const $ = function (id) { return document.getElementById(id); };
  const el = {
    summary: $('pa-summary'), search: $('pa-search'), filter: $('pa-filter'), reload: $('pa-reload'), tbody: $('pa-tbody'),
    traceForm: $('pa-trace-form'), trace: $('pa-trace'), traceClear: $('pa-trace-clear'), traceResult: $('pa-trace-result'),
    traceMsg: $('pa-trace-msg'), traceSummary: $('pa-trace-summary'), traceTbody: $('pa-trace-tbody'), traceSize: $('pa-trace-page-size'),
    modal: $('pa-modal'), title: $('pa-modal-title'), detail: $('pa-detail'),
    printsBlock: $('pa-prints-block'), printsTbody: $('pa-prints-tbody'), printsSize: $('pa-prints-page-size'),
    reprintModal: $('pa-reprint-modal'), reprintTitle: $('pa-reprint-title'), reprintBody: $('pa-reprint-body'), reprintResult: $('pa-reprint-result'),
    reprintCopies: $('pa-reprint-copies'), reprintGo: $('pa-reprint-go'), printerSummary: $('pa-printer-summary'), printerChange: $('pa-printer-change'),
    configModal: $('lp-config-modal')
  };
  const modal = new bootstrap.Modal(el.modal);
  const reprintModal = new bootstrap.Modal(el.reprintModal);
  const token = document.querySelector('input[name="__RequestVerificationToken"]').value;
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

  // ===== Danh sách PO =====

  async function loadList() {
    el.tbody.innerHTML = '<tr><td colspan="8" class="text-center py-5"><div class="spinner-border text-primary" role="status"></div></td></tr>';
    try {
      const res = await api(cfg.apiUrl);
      if (!res.success) throw new Error(res.error);
      state.rows = res.data.map(function (r, i) { r.key = i; return r; });
      render(true);
      if (res.limited) el.summary.textContent += ' (chỉ tính 50.000 lần in mới nhất)';
    } catch (err) {
      el.tbody.innerHTML = '<tr><td colspan="8" class="text-center text-danger py-5">' + esc(err.message) + '</td></tr>';
    }
  }

  function filteredRows() {
    const q = el.search.value.trim().toLowerCase();
    const f = el.filter.value;
    return state.rows.filter(function (r) {
      if (f === 'failed' && !r.failed) return false;
      if (f === 'reprint' && !r.reprintLabels) return false;
      if (!q) return true;
      return [r.po, r.defaultCode].concat(r.weeks || [], r.wos || []).some(function (v) { return String(v || '').toLowerCase().indexOf(q) >= 0; });
    });
  }

  function render(firstPage) {
    const rows = filteredRows();
    const labels = rows.reduce(function (a, r) { return a + r.labels; }, 0);
    const pcs = rows.reduce(function (a, r) { return a + r.pcs; }, 0);
    el.summary.textContent = rows.length + ' PO · ' + num(labels) + ' tem · ' + num(pcs) + ' pcs';
    table.render(firstPage);
  }

  function badges(list, cls) {
    return list && list.length ? list.map(function (l) { return '<span class="badge ' + cls + ' me-1">' + esc(l) + '</span>'; }).join('') : '<span class="text-muted">—</span>';
  }

  function rowHtml(r) {
    return '<tr>' +
      '<td><span class="fw-medium text-heading">' + (r.po ? 'P.O.#' + esc(r.po) : '<span class="text-muted">(không PO)</span>') + '</span>' +
        (r.wos.length ? '<div class="small text-muted">' + esc(r.wos.join(', ')) + '</div>' : '') + '</td>' +
      '<td class="pa-mono">' + esc(r.defaultCode) + '</td>' +
      '<td>' + badges(r.weeks, 'bg-label-secondary') + '</td>' +
      '<td class="text-end"><span class="fw-medium text-heading">' + num(r.labels) + '</span>' +
        '<div class="small text-muted">' + r.prints + ' lần in' + (r.reprintLabels ? ' · in lại ' + num(r.reprintLabels) + ' tem' : '') + '</div>' +
        (r.failed ? '<div class="small text-danger">' + r.failed + ' lần lỗi / chờ</div>' : '') + '</td>' +
      '<td class="text-end">' + num(r.pcs) + '</td>' +
      '<td>' + esc(formatDate(r.firstPrintedAt)) + '</td>' +
      '<td>' + esc(formatDate(r.lastPrintedAt)) + '</td>' +
      '<td class="text-center"><button type="button" class="btn btn-sm btn-icon btn-label-primary" data-action="view" data-key="' + r.key + '" aria-label="Xem PO ' + esc(r.po) + '" title="Xem"><i class="icon-base ti tabler-eye"></i></button></td>' +
      '</tr>';
  }

  const table = ListTable({
    tbody: el.tbody, info: $('pa-info'), pagination: $('pa-pagination'), pageSize: $('pa-page-size'),
    colspan: 8, emptyText: 'Chưa có lần in POP nào', rows: filteredRows, rowHtml: rowHtml,
    sortValue: {
      po: function (r) { return r.po; },
      code: function (r) { return r.defaultCode; },
      labels: function (r) { return r.labels; },
      pcs: function (r) { return r.pcs; },
      first: function (r) { return new Date(r.firstPrintedAt).getTime() || 0; },
      last: function (r) { return new Date(r.lastPrintedAt).getTime() || 0; }
    }
  });

  // ===== Chi tiết PO =====

  const detail = { po: null, code: null, prints: [] };

  async function openDetail(po, code) {
    detail.po = po;
    detail.code = code;
    el.title.textContent = 'PO';
    el.detail.innerHTML = SPINNER;
    el.printsBlock.classList.add('d-none');
    printsTable.reset();
    modal.show();
    await loadDetail();
  }

  async function loadDetail() {
    try {
      const res = await api(cfg.apiUrl + '/po?po=' + encodeURIComponent(detail.po || '') + '&code=' + encodeURIComponent(detail.code || ''));
      if (!res.success) throw new Error(res.error);
      renderDetail(res);
    } catch (err) {
      el.detail.innerHTML = '<div class="alert alert-danger mb-0">' + esc(err.message) + '</div>';
    }
  }

  function renderDetail(res) {
    const rows = res.rows;
    rows.forEach(function (r, i) { r.no = i + 1; });
    const counted = rows.filter(function (r) { return r.status === 'Printed' || r.status === 'Cancelled'; });
    const labels = counted.reduce(function (a, r) { return a + r.copies.first; }, 0);
    const pcs = counted.reduce(function (a, r) { return a + r.copies.first * (r.qty || 0); }, 0);
    const reprints = rows.reduce(function (a, r) { return a + r.copies.total - r.copies.first; }, 0);
    const failed = rows.length - counted.length;
    const weeks = {};
    counted.forEach(function (r) { const k = r.dateCode || '—'; weeks[k] = (weeks[k] || 0) + r.copies.first; });
    const wos = Array.from(new Set(rows.map(function (r) { return r.woName; }).filter(Boolean)));
    el.title.innerHTML = (res.po ? 'P.O.#<span class="text-primary">' + esc(res.po) + '</span>' : '(không PO)') + ' <span class="pa-mono text-muted fs-6">' + esc(res.defaultCode) + '</span>';

    let html = '<dl class="pa-info mb-4">' +
      info('Tem đã in', '<b>' + num(labels) + '</b> tem') +
      info('Pcs', num(pcs) + ' pcs') +
      info('Lần in', rows.length + (failed ? ' <span class="text-danger small">(' + failed + ' lỗi / chờ)</span>' : '')) +
      info('Tem in lại', reprints ? num(reprints) + ' tem' : '<span class="text-muted">Chưa in lại</span>') +
      info('WO', esc(wos.join(', ') || '—')) +
      info('In đầu', esc(formatDate(rows[0].printedAt))) +
      info('In gần nhất', esc(formatDate(rows[rows.length - 1].printedAt))) +
      '</dl>';
    const keys = Object.keys(weeks).sort(function (a, b) { return weekSort(a) < weekSort(b) ? -1 : 1; });
    if (keys.length) {
      html += '<h6 class="mb-2">Theo mã tuần</h6><div class="d-flex flex-wrap gap-2 mb-4">' + keys.map(function (k) {
        return '<span class="badge bg-label-primary fs-6 fw-normal">Tuần <b>' + esc(k) + '</b> · ' + num(weeks[k]) + ' tem</span>';
      }).join('') + '</div>';
    }
    el.detail.innerHTML = html;
    detail.prints = rows;
    el.printsBlock.classList.remove('d-none');
    printsTable.render();

    function info(label, value) { return '<div><dt>' + label + '</dt><dd>' + value + '</dd></div>'; }
  }

  // Mã tuần WWYY: sắp theo năm rồi tuần
  function weekSort(w) { return w && w.length === 4 ? w.slice(2) + w.slice(0, 2) : String(w || ''); }

  const printsTable = ListTable({
    tbody: el.printsTbody, info: $('pa-prints-info'), pagination: $('pa-prints-pagination'), pageSize: $('pa-prints-page-size'),
    colspan: 9, emptyText: 'Chưa có lần in nào.', rows: function () { return detail.prints; },
    rowHtml: function (r) {
      return '<tr title="' + esc(r.printTarget || '') + '"><td>' + r.no + '</td>' +
        '<td>' + esc(r.dateCode || '—') + '</td><td class="text-end">' + esc(r.qty == null ? '' : r.qty) + '</td>' +
        '<td class="small">' + esc(r.woName || '—') + '</td>' +
        '<td title="' + esc(r.employeeName || '') + '">' + esc(r.employeeCode) + '</td><td class="text-nowrap">' + esc(formatDate(r.printedAt)) + '</td>' +
        '<td class="text-center">' + copiesHtml(r) + '</td><td>' + statusHtml(r) + '</td>' +
        '<td class="text-center">' + reprintButton(r) + '</td></tr>';
    },
    sortValue: {
      week: function (r) { return weekSort(r.dateCode); },
      printed: function (r) { return new Date(r.printedAt).getTime() || 0; }
    }
  });

  function statusBadge(s) {
    return s === 'Printed' ? '<span class="badge bg-label-success">Đã in</span>'
      : s === 'Pending' ? '<span class="badge bg-label-warning">Chờ kết quả</span>'
        : s === 'Error' ? '<span class="badge bg-label-danger">Lỗi</span>'
          : s === 'Cancelled' ? '<span class="badge bg-label-secondary">Huỷ</span>' : esc(s);
  }
  function statusHtml(r) {
    return statusBadge(r.status) + (r.printError ? '<div class="small ' + (r.status === 'Cancelled' ? 'text-muted' : 'text-danger') + '">' + esc(r.printError) + '</div>' : '');
  }

  // Ô "Tem đã in": tem in thật của lần in (huỷ = phần đã in) + tem in lại, rê chuột xem chi tiết
  function copiesTip(c) {
    return 'Lần đầu ' + c.first + ' tem' + (c.reprints ? ' · In lại ' + c.reprints + ' lần (' + c.reprintCopies.join(' + ') + ' tem)' : ' · chưa in lại');
  }
  function copiesHtml(r) {
    const c = r.copies;
    return '<span class="badge ' + (c.reprints ? 'bg-label-info' : 'bg-label-secondary') + '" title="' + esc(copiesTip(c)) + '">' + num(c.total) + '</span>' +
      (c.reprints ? '<div class="small text-muted">in lại ' + c.reprints + '</div>' : '');
  }

  function reprintButton(r) {
    return '<button type="button" class="btn btn-sm btn-icon btn-label-primary" data-reprint="' + r.id + '" title="In lại" aria-label="In lại lần in #' + r.id + '">' +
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
    if (!same) { el.traceResult.classList.add('d-none'); traceMessage(SPINNER); }
    try {
      const res = await api(cfg.apiUrl + '/search?q=' + encodeURIComponent(q));
      if (!res.success) throw new Error(res.error);
      const rows = res.rows || [];
      traced.q = q;
      traced.rows = rows;
      if (!rows.length) {
        el.traceResult.classList.add('d-none');
        traceMessage('<div class="text-muted text-center py-3">Không tìm thấy lần in nào có PO / mã tuần / mã SP / WO / mã NV chứa "' + esc(q) + '"</div>');
        return;
      }
      traceMessage('');
      const pos = {};
      let labels = 0, pcs = 0;
      rows.forEach(function (r) { pos[(r.po || '') + '|' + r.defaultCode] = true; labels += r.copies.first; pcs += r.copies.first * (r.qty || 0); });
      el.traceSummary.innerHTML = '<b>' + rows.length + '</b> lần in · <b>' + num(labels) + '</b> tem · <b>' + num(pcs) + '</b> pcs · <b>' + Object.keys(pos).length + '</b> PO' +
        (res.limited ? ' <span class="text-warning">(chỉ hiện ' + rows.length + ' lần in mới nhất)</span>' : '');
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
    tbody: el.traceTbody, info: $('pa-trace-info'), pagination: $('pa-trace-pagination'), pageSize: $('pa-trace-page-size'),
    colspan: 10, emptyText: 'Không có lần in nào.', rows: function () { return traced.rows; },
    rowHtml: function (r) {
      const q = traced.q;
      return '<tr><td><button type="button" class="btn btn-sm btn-text-primary px-1" data-open-po="' + esc(r.po || '') + '" data-code="' + esc(r.defaultCode) + '" title="Mở PO">' +
        (r.po ? hl(r.po, q) : '(không PO)') + '</button></td>' +
        '<td class="pa-mono">' + hl(r.defaultCode, q) + '</td><td>' + hl(r.dateCode || '—', q) + '</td>' +
        '<td class="text-end">' + esc(r.qty == null ? '' : r.qty) + '</td><td class="small">' + hl(r.woName || '—', q) + '</td>' +
        '<td title="' + esc(r.employeeName || '') + '">' + hl(r.employeeCode, q) + '</td><td class="text-nowrap">' + esc(formatDate(r.printedAt)) + '</td>' +
        '<td class="text-center">' + copiesHtml(r) + '</td><td>' + statusHtml(r) + '</td><td class="text-center">' + reprintButton(r) + '</td></tr>';
    },
    sortValue: {
      po: function (r) { return r.po || ''; },
      code: function (r) { return r.defaultCode || ''; },
      week: function (r) { return weekSort(r.dateCode); },
      printed: function (r) { return new Date(r.printedAt).getTime() || 0; },
      copies: function (r) { return r.copies.total; }
    }
  });
  el.traceSize.value = '50';
  el.printsSize.value = '50';

  function clearTrace() {
    el.trace.value = '';
    traced.q = '';
    traced.rows = [];
    el.traceResult.classList.add('d-none');
    traceMessage('');
    el.traceClear.classList.add('d-none');
    el.trace.focus();
  }

  // ===== In lại =====
  // Như /admin/walter-inbox: hình tem (mẫu hiện tại + giá trị đã lưu), tem đã in, lịch sử in, cảnh báo mẫu đã sửa sau lần in.
  // Máy in = cấu hình đang dùng của trình duyệt (chung /pop), Đổi cấu hình = lưu luôn. Người in = tài khoản admin (server ghi).
  // Bootstrap không chồng modal: mở từ chi tiết PO thì ẩn chi tiết, đóng In lại thì mở lại; Đổi cấu hình thì ẩn In lại rồi mở lại.

  const rp = { id: null, busy: false, ok: false, fromDetail: false, toConfig: false, printed: false };

  const printerConfig = window.ToastPrinterConfig.create({
    printers: cfg.printers,
    agentUrl: cfg.agentUrl,
    testConnection: function (body) { return api(cfg.apiUrl + '/test-connection', body); },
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
      let html = '<dl class="pa-info mb-0">' +
        info('PO', r.po ? 'P.O.#' + esc(r.po) : '—') +
        info('Mã SP', '<span class="pa-mono">' + esc(r.defaultCode) + '</span>') +
        info('Mã tuần', esc(r.dateCode || '—')) +
        info('CP QTY', esc(r.qty == null ? '—' : r.qty)) +
        info('WO', esc(r.woName || '—')) +
        info('In lần đầu', esc(formatDate(r.printedAt)) + ' · ' + esc(r.employeeCode)) +
        info('Tem đã in', '<b>' + num(c.total) + '</b> <span class="text-muted small">(' + esc(copiesTip(c)) + ')</span>') +
        '</dl>';
      html += historyHtml(res.history || []);
      if (res.templateChanged) {
        html += '<div class="alert alert-warning mt-3 mb-0"><i class="icon-base ti tabler-alert-triangle me-1"></i>Mẫu tem đã sửa ' + esc(formatDate(res.templateUpdatedAt)) +
          ' sau lần in: in lại sẽ theo <b>mẫu hiện tại</b> (giá trị trong mẫu như UPC, CP QTY có thể đã đổi), PO và mã tuần giữ nguyên.</div>';
      }
      if (res.error) {
        html += '<div class="alert alert-danger mt-3 mb-0">' + esc(res.error) + '</div>';
      } else if (res.preview && res.preview.success) {
        html += '<div class="text-center mt-3">' + res.preview.images.map(function (b64, i) {
          return '<img class="pa-label-img" src="data:image/png;base64,' + b64 + '" alt="Hình tem ' + (i + 1) + '" />';
        }).join('') + '</div>';
      } else {
        html += '<div class="text-muted small mt-3">Không vẽ được hình tem' + (res.preview && res.preview.error ? ': ' + esc(res.preview.error) : '') + ' (vẫn in được).</div>';
      }
      el.reprintTitle.innerHTML = 'In lại tem POP ' + (r.po ? '<span class="text-primary">P.O.#' + esc(r.po) + '</span>' : '') + ' <span class="text-muted fs-6">' + esc(r.dateCode || '') + '</span>';
      el.reprintBody.innerHTML = html;
      rp.ok = !res.error;
    } catch (err) {
      el.reprintBody.innerHTML = '<div class="alert alert-danger mb-0">' + esc(err.message) + '</div>';
    }
    updateReprint();

    function info(label, value) { return '<div><dt>' + label + '</dt><dd>' + value + '</dd></div>'; }
  }

  // Lịch sử in: lần đầu + từng lần in lại (kể cả lỗi), cũ trước; dòng mới nhất tô nhẹ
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
          '<td>' + statusHtml(h) + '</td></tr>';
      }).join('') + '</tbody></table></div>';
  }

  function reprintResult(type, msg) {
    el.reprintResult.classList.toggle('d-none', !type);
    el.reprintResult.innerHTML = type ? '<div class="alert alert-' + type + ' mb-0">' + esc(msg) + '</div>' : '';
  }

  function copiesValue() {
    const n = parseInt(el.reprintCopies.value, 10);
    return Math.min(Math.max(isNaN(n) ? 1 : n, 1), MAX);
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
      const res = await api(cfg.apiUrl + '/log/' + rp.id + '/reprint', { copies: n, printer: printerConfig.config() });
      if (!res.success) throw new Error(res.error);
      const printed = res.printed || {};
      if (printed.agent) {
        // HTTP trực tiếp / qua Node: trình duyệt gửi, báo lại kết quả để ghi log
        try {
          await printerConfig.send(printed.agent);
          await api(cfg.apiUrl + '/log/result', { ids: res.logIds || [], ok: true });
        } catch (err) {
          await api(cfg.apiUrl + '/log/result', { ids: res.logIds || [], ok: false, error: err.message }).catch(function () { /* bỏ qua */ });
          throw new Error((err.uncertain ? 'Không rõ đã in (xem máy in, chưa ra thì In lại): ' : 'Chưa in được: ') + err.message);
        }
      }
      rp.printed = true;
      reprintResult('success', 'Đã in lại ' + n + ' tem · ' + (printed.target || printed.printerName || '') + ' · ' + new Date().toLocaleTimeString('vi-VN'));
      await loadReprint();
    } catch (err) {
      reprintResult('danger', 'Không in lại được: ' + err.message);
      if (rp.id != null) await loadReprint();
    } finally {
      rp.busy = false;
      updateReprint();
    }
  }

  // ===== Tiện ích =====

  function hl(text, q) {
    const s = String(text || ''), i = s.toLowerCase().indexOf(q.toLowerCase());
    if (i < 0) return esc(s);
    return esc(s.slice(0, i)) + '<mark class="px-0">' + esc(s.slice(i, i + q.length)) + '</mark>' + esc(s.slice(i + q.length));
  }

  function num(v) { return Number(v || 0).toLocaleString('vi-VN'); }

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

  el.search.addEventListener('input', function () { render(true); });
  el.filter.addEventListener('change', function () { render(true); });
  el.reload.addEventListener('click', function () { el.search.value = ''; el.filter.value = ''; table.reset(); loadList(); });
  el.tbody.addEventListener('click', function (e) {
    const b = e.target.closest('[data-action="view"]');
    if (!b) return;
    const r = state.rows[parseInt(b.dataset.key, 10)];
    if (r) openDetail(r.po, r.defaultCode);
  });
  window.ToastRowClick.button(el.tbody, '[data-action="view"]');
  el.traceForm.addEventListener('submit', trace);
  el.traceClear.addEventListener('click', clearTrace);
  el.traceResult.addEventListener('click', function (e) {
    const r = e.target.closest('[data-reprint]');
    if (r) { openReprint(parseInt(r.dataset.reprint, 10)); return; }
    const b = e.target.closest('[data-open-po]');
    if (b) openDetail(b.dataset.openPo, b.dataset.code);
  });
  el.printsTbody.addEventListener('click', function (e) { const r = e.target.closest('[data-reprint]'); if (r) openReprint(parseInt(r.dataset.reprint, 10)); });
  el.reprintGo.addEventListener('click', doReprint);
  el.printerChange.addEventListener('click', function () { rp.toConfig = true; reprintModal.hide(); });
  el.reprintModal.addEventListener('click', function (e) {
    const b = e.target.closest('[data-copies]');
    if (b) el.reprintCopies.value = Math.min(Math.max(copiesValue() + parseInt(b.dataset.copies, 10), 1), MAX);
  });
  // Đóng In lại: sang modal máy in (Đổi cấu hình), về chi tiết PO (mở từ đó), cập nhật danh sách / truy xuất nếu vừa in
  el.reprintModal.addEventListener('hidden.bs.modal', function () {
    if (rp.toConfig) { rp.toConfig = false; printerConfig.open(); return; }
    if (rp.printed) { if (traced.q) trace(); loadList(); }
    rp.id = null;
    if (rp.fromDetail) { rp.fromDetail = false; modal.show(); loadDetail(); }
  });
  el.configModal.addEventListener('hidden.bs.modal', function () { if (rp.id != null && !el.reprintModal.classList.contains('show')) { renderPrinter(); reprintModal.show(); } });

  loadList();
})();
