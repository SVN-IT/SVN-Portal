/**
 * Log sản lượng - /admin/production-log (bảng dùng chung SVN_ProductionInputLogs: Toast, Twist, Nhập kết quả sản xuất SVN-Portal...).
 * Tải theo khoảng ngày date_finished (mặc định hôm nay, tối đa 2000 dòng mới nhất); tìm / lọc status ở trình duyệt.
 * Sửa product_qty + date_finished, xoá (hỏi lại). Không thêm dòng.
 */
(function () {
  'use strict';

  const cfg = window.ProductionLogPage;
  const notyf = new Notyf({ duration: 3000, position: { x: 'right', y: 'top' }, dismissible: true });
  const token = document.querySelector('input[name="__RequestVerificationToken"]').value;
  const $ = function (id) { return document.getElementById(id); };
  const el = {
    summary: $('pl-summary'), range: $('pl-range'), search: $('pl-search'), status: $('pl-filter-status'), tbody: $('pl-tbody'),
    modal: $('pl-modal'), title: $('pl-modal-title'), form: $('pl-form'), save: $('pl-save'), detail: $('pl-detail'), warn: $('pl-warn'),
    qty: $('pl-qty'), qtyError: $('pl-qty-error'), date: $('pl-date'), dateError: $('pl-date-error')
  };
  const modal = new bootstrap.Modal(el.modal);
  const state = { rows: [], editing: null, limited: false };

  function today() {
    const d = new Date();
    return d.getFullYear() + '-' + pad(d.getMonth() + 1) + '-' + pad(d.getDate());
  }
  function pad(n) { return String(n).padStart(2, '0'); }

  // Khoảng ngày: ô hiện dd/mm/yyyy, giá trị yyyy-mm-dd; chọn xong 2 ngày (hoặc 1 ngày rồi đóng lịch) thì tải
  const rangePicker = flatpickr(el.range, {
    mode: 'range', dateFormat: 'Y-m-d', altInput: true, altFormat: 'd/m/Y', allowInput: false, defaultDate: [today(), today()],
    locale: { rangeSeparator: ' → ', firstDayOfWeek: 1 },
    onClose: function (dates) {
      if (dates.length === 1) rangePicker.setDate([dates[0], dates[0]], false);
      loadList();
    }
  });
  // Giờ hoàn thành: 24h có giây (không dùng input datetime vì hiện 12h theo máy)
  const datePicker = flatpickr(el.date, {
    enableTime: true, enableSeconds: true, time_24hr: true, dateFormat: 'Y-m-d H:i:S', altInput: true, altFormat: 'd/m/Y H:i:S',
    allowInput: true, locale: { firstDayOfWeek: 1 }
  });

  function rangeValue() {
    const d = rangePicker.selectedDates;
    const f = function (x) { return x.getFullYear() + '-' + pad(x.getMonth() + 1) + '-' + pad(x.getDate()); };
    if (!d.length) return { from: today(), to: today() };
    return { from: f(d[0]), to: f(d[d.length - 1]) };
  }

  async function api(url, options) {
    const res = await fetch(url, Object.assign({
      headers: { 'Content-Type': 'application/json', 'X-Requested-With': 'XMLHttpRequest', 'RequestVerificationToken': token }
    }, options));
    if (res.status === 401) {
      window.location.href = cfg.loginUrl + '?returnUrl=' + encodeURIComponent(window.location.pathname);
      throw new Error('Phiên đăng nhập đã hết hạn.');
    }
    if (!res.ok) throw new Error('Lỗi máy chủ (' + res.status + ').');
    return res.json();
  }

  async function loadList() {
    el.tbody.innerHTML = '<tr><td colspan="10" class="text-center py-5"><div class="spinner-border text-primary" role="status"></div></td></tr>';
    const r = rangeValue();
    try {
      const res = await api(cfg.apiUrl + '?from=' + r.from + '&to=' + r.to, { method: 'GET' });
      if (!res.success) throw new Error(res.error);
      state.rows = res.data;
      state.limited = res.limited;
      fillStatuses();
      render(true);
    } catch (err) {
      el.summary.textContent = '';
      el.tbody.innerHTML = '<tr><td colspan="10" class="text-center text-danger py-5">' + esc(err.message) + '</td></tr>';
    }
  }

  // Danh sách status lấy từ dữ liệu đang tải, giữ lựa chọn nếu còn
  function fillStatuses() {
    const current = el.status.value;
    const list = Array.from(new Set(state.rows.map(function (r) { return r.status || ''; }))).sort();
    el.status.innerHTML = '<option value="">Tất cả status</option>' +
      list.map(function (s) { return '<option value="' + esc(s) + '">' + (s ? esc(s) : '(trống)') + '</option>'; }).join('');
    el.status.value = list.indexOf(current) >= 0 ? current : '';
  }

  function filteredRows() {
    const status = el.status.value;
    const q = el.search.value.trim().toLowerCase();
    return state.rows.filter(function (r) {
      if (status && (r.status || '') !== status) return false;
      if (!q) return true;
      return [r.id, r.productId, r.defaultCode, r.woCode, r.masterWoCode, r.serialCode]
        .some(function (v) { return v != null && String(v).toLowerCase().indexOf(q) >= 0; });
    });
  }

  function summary(rows) {
    const qty = rows.reduce(function (s, r) { return s + (r.productQty || 0); }, 0);
    const r = rangeValue();
    el.summary.textContent = rows.length + ' dòng · tổng qty ' + num(qty) + ' · ' + dmy(r.from) + (r.to !== r.from ? ' → ' + dmy(r.to) : '') +
      (state.limited ? ' (chỉ tải 2000 dòng mới nhất, chọn khoảng ngày ngắn hơn)' : '');
  }

  // "2026-12-04T10:05:03" (giờ VN không múi giờ) → "04/12/2026 10:05:03"
  function dateText(v) {
    if (!v) return '';
    const m = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2}):(\d{2})/.exec(v);
    return m ? m[3] + '/' + m[2] + '/' + m[1] + ' ' + m[4] + ':' + m[5] + ':' + m[6] : v;
  }
  function dateValue(v) {
    const m = /^(\d{4}-\d{2}-\d{2})T(\d{2}:\d{2}:\d{2})/.exec(v || '');
    return m ? m[1] + ' ' + m[2] : '';
  }
  function dmy(ymd) { const p = ymd.split('-'); return p[2] + '/' + p[1] + '/' + p[0]; }
  function num(v) { return v == null ? '' : Number(v).toLocaleString('vi-VN', { maximumFractionDigits: 4 }); }

  function boxHtml(b) {
    if (!b) return '<span class="text-muted">—</span>';
    return '<span class="badge ' + (b.current ? 'bg-label-success' : 'bg-label-secondary') + '" title="' +
      (b.current ? 'Dòng đang ghi của box' : 'Dòng đã chốt của box (lần vào làm trước)') + '">Box ' + b.no + '</span>' +
      (b.status === 'Open' ? ' <span class="badge bg-label-primary">Đang quét</span>' : '') +
      '<div class="small text-muted text-truncate" style="max-width: 130px;">' + esc(b.wo) + '</div>';
  }

  function rowHtml(r) {
    return '<tr>' +
      '<td class="text-muted">' + r.id + '</td>' +
      '<td>' + (r.defaultCode ? '<span class="fw-medium text-heading">' + esc(r.defaultCode) + '</span><div class="small text-muted">' + esc(r.productId) + '</div>' : esc(r.productId)) + '</td>' +
      '<td>' + esc(r.woCode) + '</td>' +
      '<td class="small">' + esc(r.masterWoCode) + '</td>' +
      '<td class="fw-medium text-heading text-end">' + num(r.productQty) + '</td>' +
      '<td class="small">' + dateText(r.dateFinished) + '</td>' +
      '<td>' + (r.status ? '<span class="badge ' + (r.status === 'Toast' ? 'bg-label-primary' : 'bg-label-secondary') + '">' + esc(r.status) + '</span>' : '<span class="text-muted">—</span>') + '</td>' +
      '<td class="small text-truncate" style="max-width: 160px;">' + esc(r.serialCode) + '</td>' +
      '<td>' + boxHtml(r.box) + '</td>' +
      '<td><div class="d-flex gap-1">' +
        '<button type="button" class="btn btn-sm btn-icon btn-label-primary" data-action="edit" data-id="' + r.id + '" aria-label="Sửa" title="Sửa"><i class="icon-base ti tabler-edit"></i></button>' +
        '<button type="button" class="btn btn-sm btn-icon btn-label-danger" data-action="delete" data-id="' + r.id + '" aria-label="Xoá" title="Xoá"><i class="icon-base ti tabler-trash"></i></button>' +
      '</div></td></tr>';
  }

  const table = ListTable({
    tbody: el.tbody, info: $('pl-info'), pagination: $('pl-pagination'), pageSize: $('pl-page-size'),
    colspan: 10, emptyText: 'Không có dòng nào', rows: filteredRows, rowHtml: rowHtml,
    sortValue: {
      id: function (r) { return r.id; },
      product: function (r) { return r.defaultCode || String(r.productId || ''); },
      wo: function (r) { return r.woCode || ''; },
      qty: function (r) { return r.productQty || 0; },
      date: function (r) { return r.dateFinished || ''; },
      status: function (r) { return r.status || ''; }
    }
  });

  function render(firstPage) {
    summary(filteredRows());
    table.render(firstPage);
  }

  // Cảnh báo trong modal: dòng của box Toast / dòng không phải Toast
  function warnings(r) {
    const list = [];
    if (r.box && r.box.current && r.box.status === 'Open')
      list.push('Dòng đang ghi của <strong>Box ' + r.box.no + '</strong> (đang quét): lô quét kế tiếp Toast tính lại số của dòng này (= pcs box − dòng đã chốt), số sửa sẽ bị ghi đè.');
    else if (r.box)
      list.push('Dòng của <strong>Box ' + r.box.no + '</strong> · ' + esc(r.box.wo) + ': số sửa giữ nguyên tới khi box bị sửa ở Menu → Box / Đóng gói (Toast tính lại theo pcs box).');
    if (r.status !== 'Toast')
      list.push('Dòng không do Toast ghi (status ' + esc(r.status || 'trống') + '): có thể là Twist / màn Nhập kết quả sản xuất SVN-Portal, job đồng bộ Viindoo có thể đọc dòng này.');
    return list;
  }

  function openForm(r) {
    state.editing = r;
    el.title.textContent = 'Sửa dòng #' + r.id;
    el.detail.innerHTML =
      '<dt class="col-4 fw-normal text-muted">Sản phẩm</dt><dd class="col-8">' + esc(r.defaultCode || '') + ' (' + esc(r.productId) + ')</dd>' +
      '<dt class="col-4 fw-normal text-muted">wo_code</dt><dd class="col-8">' + esc(r.woCode) + '</dd>' +
      '<dt class="col-4 fw-normal text-muted">Status / state</dt><dd class="col-8">' + esc(r.status) + ' · ' + esc(r.state) + '</dd>' +
      '<dt class="col-4 fw-normal text-muted">Box Toast</dt><dd class="col-8 mb-0">' + (r.box ? 'Box ' + r.box.no + ' · ' + esc(r.box.wo) + (r.box.current ? ' (đang ghi)' : ' (đã chốt)') : '—') + '</dd>';
    el.warn.innerHTML = warnings(r).map(function (w) { return '<div class="alert alert-warning small py-2 mb-3">' + w + '</div>'; }).join('');
    el.qty.value = r.productQty == null ? '' : String(r.productQty);
    datePicker.setDate(dateValue(r.dateFinished) || null, false, 'Y-m-d H:i:S');
    clearErrors();
    modal.show();
  }

  function clearErrors() {
    el.qty.classList.remove('is-invalid');
    el.qtyError.textContent = '';
    el.dateError.textContent = '';
  }

  async function save(e) {
    e.preventDefault();
    clearErrors();
    const text = el.qty.value.trim().replace(',', '.');
    const qty = text === '' ? NaN : Number(text);
    if (isNaN(qty) || qty < 0) {
      el.qty.classList.add('is-invalid');
      el.qtyError.textContent = 'Số lượng phải là số ≥ 0.';
      return;
    }
    if (!el.date.value) { el.dateError.textContent = 'Chọn giờ hoàn thành.'; return; }
    setBusy(true);
    try {
      const res = await api(cfg.apiUrl + '/' + state.editing.id, { method: 'POST', body: JSON.stringify({ qty: qty, dateFinished: el.date.value }) });
      if (!res.success) {
        if (res.field === 'qty') { el.qty.classList.add('is-invalid'); el.qtyError.textContent = res.error; return; }
        if (res.field === 'date') { el.dateError.textContent = res.error; return; }
        throw new Error(res.error);
      }
      modal.hide();
      notyf.success(res.message);
      await loadList();
    } catch (err) {
      notyf.error(err.message);
    } finally {
      setBusy(false);
    }
  }

  async function confirmDelete(r) {
    const result = await Swal.fire({
      title: 'Xoá dòng #' + r.id + '?',
      html: '<strong>' + esc(r.woCode || '') + '</strong> · qty <strong>' + num(r.productQty) + '</strong> · ' + dateText(r.dateFinished) +
        '<br><span class="small text-muted">Xoá vĩnh viễn khỏi SVN_ProductionInputLogs, không khôi phục được.' +
        (r.box ? '<br>Box ' + r.box.no + ' (' + esc(r.box.wo) + ') bỏ liên kết dòng này' +
          (r.box.current && r.box.status === 'Open' ? '; lô quét kế tiếp sẽ tạo dòng mới cho box.' : '.') : '') +
        (r.status !== 'Toast' ? '<br>Dòng không do Toast ghi (status ' + esc(r.status || 'trống') + ').' : '') + '</span>',
      icon: 'warning', showCancelButton: true, confirmButtonText: 'Xoá', cancelButtonText: 'Huỷ', focusCancel: true,
      buttonsStyling: false, customClass: { confirmButton: 'btn btn-danger me-2', cancelButton: 'btn btn-label-secondary' }
    });
    if (!result.isConfirmed) return;
    try {
      const res = await api(cfg.apiUrl + '/' + r.id + '/delete', { method: 'POST' });
      if (!res.success) throw new Error(res.error);
      notyf.success(res.message);
      await loadList();
    } catch (err) {
      notyf.error(err.message);
    }
  }

  function setBusy(busy) {
    el.save.disabled = busy;
    el.save.innerHTML = busy ? '<span class="spinner-border spinner-border-sm me-1"></span>Đang lưu...' : '<i class="icon-base ti tabler-device-floppy me-1"></i>Lưu';
  }

  function esc(s) {
    return String(s == null ? '' : s).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;').replace(/'/g, '&#39;');
  }

  el.search.addEventListener('input', function () { render(true); });
  el.status.addEventListener('change', function () { render(true); });
  // Tải lại: về hôm nay, xoá tìm + lọc
  $('pl-reload').addEventListener('click', function () {
    el.search.value = '';
    el.status.value = '';
    rangePicker.setDate([today(), today()], false);
    table.reset();
    loadList();
  });
  el.tbody.addEventListener('click', function (e) {
    const btn = e.target.closest('button[data-action]');
    if (!btn) return;
    const r = state.rows.find(function (x) { return x.id === parseInt(btn.dataset.id, 10); });
    if (!r) return;
    if (btn.dataset.action === 'edit') openForm(r); else confirmDelete(r);
  });
  window.ToastRowClick.button(el.tbody, '[data-action="edit"]');
  el.form.addEventListener('submit', save);

  loadList();
})();
