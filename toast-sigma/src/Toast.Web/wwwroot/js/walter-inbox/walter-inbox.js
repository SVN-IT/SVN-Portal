/**
 * Walter Inbox - /walter-inbox: in tem carton Flex bằng tay (Features/WalterInbox).
 * Mã NV (1 lần, nhớ trong tab) -> chọn mẫu tem (mở WO thì tự chọn theo mã sản phẩm) -> nhập PO, D/C (Lot Code = mã tuần WWYY của D/C, tự tính), QTY / thùng, số thùng / pallet
 * (PO đã in tự điền) -> xem trước thùng kế tiếp -> In n thùng (nhập số pcs thì tự chia, thùng cuối lẻ): mỗi thùng 1 Carton ID duy nhất C-yymmdd-0001,
 * vào pallet đang mở của PO, đủ thì sang pallet mới (Pallet mới = chốt sớm). Server TCP: theo dõi Đã in x / n thùng, Dừng / Chạy tiếp / Huỷ
 * (thùng chưa in: ID bỏ), In nốt phần còn lại (ID mới).
 * Khoá ô giống POP: có giá trị thì khoá, bấm ổ khoá để sửa, bấm ra ngoài tự khoá. Bảng Đã in gần đây: In lại đúng thùng (ghi log).
 */
(function () {
  'use strict';

  const cfg = window.WalterInboxPage;
  const MAX_CARTONS = 200, MAX_COPIES = 10;
  const DPMM_BY_DPI = { 300: 12, 600: 24 };
  const EMP_KEY = 'toast.walterInbox.employee';
  // Biến nhập ở card 3 (không hiện ở bảng Giá trị trên tem)
  const INPUT_KEYS = ['DC', 'QTY', 'PO', 'LOT_ID'];
  const AUTO_KEYS = ['CARTON_ID', 'PALLET_ID', 'QR'];
  // Nhãn cột Lấy từ (màu giống Menu → In tem ở trạm)
  const SOURCE_LABEL = {
    template: ['secondary', 'mẫu tem'], wo: ['info', 'Viindoo'], auto: ['success', 'tự sinh'], input: ['primary', 'nhập'], manual: ['warning', 'nhập tay']
  };
  const notyf = window.notyf;
  const token = document.querySelector('input[name="__RequestVerificationToken"]').value;

  const $ = function (id) { return document.getElementById(id); };
  const el = {
    empForm: $('wi-emp-form'), emp: $('wi-emp'), empShow: $('wi-emp-show'), empName: $('wi-emp-name'), empChange: $('wi-emp-change'),
    woForm: $('wi-wo-form'), wo: $('wi-wo'), woOpen: $('wi-wo-open'), woClear: $('wi-wo-clear'), woLock: $('wi-wo-lock'),
    woInfo: $('wi-wo-info'), woWarn: $('wi-wo-warn'), woProblem: $('wi-wo-problem'),
    tplQ: $('wi-tpl-q'), tplSearch: $('wi-tpl-search'), tplToggle: $('wi-tpl-toggle'), tplLock: $('wi-tpl-lock'), tpls: $('wi-tpls'), tplWarn: $('wi-tpl-warn'),
    inputs: $('wi-inputs'), inputsEmpty: $('wi-inputs-empty'),
    po: $('wi-po'), dc: $('wi-dc'), dcText: $('wi-dc-text'), lot: $('wi-lot'), lotText: $('wi-lot-text'), qty: $('wi-qty'), qtyText: $('wi-qty-text'),
    per: $('wi-per'), pallet: $('wi-pallet'),
    vars: $('wi-vars'),
    printerSummary: $('wi-printer-summary'), configOpen: $('wi-config-open'),
    pcs: $('wi-pcs'), plan: $('wi-plan'), cartons: $('wi-cartons'), cartonsMinus: $('wi-cartons-minus'), cartonsPlus: $('wi-cartons-plus'),
    copies: $('wi-copies'), copiesMinus: $('wi-copies-minus'), copiesPlus: $('wi-copies-plus'),
    print: $('wi-print'), hint: $('wi-hint'), result: $('wi-result'), job: $('wi-job'),
    recent: $('wi-recent'), recentCode: $('wi-recent-code')
  };

  const state = {
    employee: loadEmployee(), // { code, name }
    wo: null,                 // WO đang mở (hiển thị), null = in không theo WO
    woData: null,             // dữ liệu WO gửi lại server khi chọn mẫu
    woLocked: false,
    templates: [],            // mọi mẫu Walter Inbox · Carton
    template: null,
    tplLocked: false,
    product: null,            // { code, name, customerPartNumber, qtyPerCode } của mẫu đang chọn
    vars: [],                 // [{ key, label, source, value, optional, locked }]
    // Card 3 (giữ khi đổi mẫu / WO). dc = yyMMdd, lot = Lot Code = mã tuần WWYY của D/C (khoá cứng)
    input: { po: '', dc: todayDc(), lot: '', qty: '', per: '' },
    locks: { po: false, dc: true, lot: false, qty: false, per: false },
    poInfo: null,             // PO + mã SP (server): pallet đang mở, số thùng / pallet lần trước, số thùng đã in
    poKey: '',                // mã SP + PO của poInfo đang hiện
    closeArmed: null,         // nút Pallet mới: bấm 2 lần
    printing: false
  };

  // ===== API =====

  async function api(path, body) {
    const res = await fetch(cfg.apiUrl + path, body === undefined ? { headers: { 'X-Requested-With': 'XMLHttpRequest' } } : {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'X-Requested-With': 'XMLHttpRequest', 'RequestVerificationToken': token },
      body: JSON.stringify(body)
    });
    if (!res.ok) throw new Error('Lỗi máy chủ (' + res.status + ').');
    return res.json();
  }

  // Khung xem trước gọi previewUrl với chính hàm request này (đường dẫn đầy đủ)
  async function request(url, options) {
    const res = await fetch(url, Object.assign({ headers: { 'Content-Type': 'application/json', 'X-Requested-With': 'XMLHttpRequest', 'RequestVerificationToken': token } }, options));
    if (!res.ok) throw new Error('Lỗi máy chủ (' + res.status + ').');
    return res.json();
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
      const res = await api('/employee', { code: 'SVN' + digits });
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
    setBusy(el.woOpen, true, 'Đang mở...');
    try {
      const res = await api('/wo?wo=' + encodeURIComponent(code));
      if (!res.success) throw new Error(res.error);
      state.wo = res.wo;
      state.woData = res.woData;
      state.woLocked = true;
      el.wo.value = res.wo.name;
      // WO đã in PO nào: tự điền PO (đổi được, bấm ổ khoá)
      if (res.lastPo) { state.input.po = res.lastPo; state.locks.po = true; }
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
    el.wo.classList.toggle('wi-locked', locked);
    el.woOpen.disabled = locked;
    el.woClear.disabled = !state.wo || locked;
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
      row('Mã khách', orDash(w.customerPartNumber)) +
      row('SL lệnh', esc(w.productQty)) +
      row('Quy cách', w.qtyPerCode ? esc(w.qtyPerCode) + ' pcs / carton' : '<span class="text-muted">—</span>') +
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
      notyf.error(err.message);
    }
    renderTemplates();
  }

  function isTplLocked() { return !!state.template && state.tplLocked; }

  // Ổ khoá mẫu tem (giống POP): khoá = ẩn ô tìm, chỉ hiện mẫu đang chọn; mở khoá = tìm / chọn như cũ, chọn xong tự khoá
  function renderTplLock() {
    const locked = isTplLocked();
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
    el.tplSearch.classList.remove('d-none');
    el.tplToggle.classList.add('d-none');
    renderTemplates();
    el.tplQ.focus();
  }

  // Giống màn In tem admin: có ô tìm (gõ mã) thì hiện kết quả tìm; không thì mẫu của sản phẩm thuộc WO đang mở (+ mẫu đang chọn)
  function renderTemplates() {
    renderTplLock();
    if (isTplLocked()) {
      const t = state.template;
      el.tpls.innerHTML = '<label class="wi-tpl is-selected is-locked">' +
        '<input class="form-check-input mt-0" type="radio" name="wi-tpl" value="' + t.id + '" checked disabled />' +
        '<span class="flex-grow-1"><span class="fw-medium text-heading">' + esc(t.defaultCode) + '</span>' +
        ' <span class="text-muted small ms-1">' + esc(t.type) + ' · ' + esc(t.size) + ' · ' + t.dpi + ' dpi</span></span>' +
        '<i class="icon-base ti tabler-lock text-muted"></i></label>';
      return;
    }
    const q = el.tplQ.value.trim().toUpperCase();
    const searching = !el.tplSearch.classList.contains('d-none') && !!q;
    const selected = state.template && state.template.id;
    const woCode = state.wo ? String(state.wo.productCode || '').toUpperCase() : '';
    const list = state.templates.filter(function (t) {
      return searching ? t.defaultCode.toUpperCase().indexOf(q) >= 0 : (woCode && t.defaultCode.toUpperCase() === woCode) || t.id === selected;
    });
    if (!list.length) {
      el.tpls.innerHTML = '<div class="wi-empty">' + (searching ? 'Không tìm thấy mẫu tem nào khớp "' + esc(el.tplQ.value.trim()) + '"'
        : state.wo ? 'Sản phẩm ' + esc(state.wo.productCode) + ' chưa có mẫu tem. Bấm Tìm mẫu khác, hoặc thêm ở Quản trị → Mẫu tem.'
          : 'Nhập WO hoặc tìm theo mã sản phẩm để hiện các mẫu tem') + '</div>';
      return;
    }
    el.tpls.innerHTML = list.map(function (t) {
      const on = t.id === selected;
      return '<label class="wi-tpl' + (on ? ' is-selected' : '') + '">' +
        '<input class="form-check-input mt-0" type="radio" name="wi-tpl" value="' + t.id + '"' + (on ? ' checked' : '') + ' />' +
        '<span class="flex-grow-1"><span class="fw-medium text-heading">' + esc(t.defaultCode) + '</span>' +
        ' <span class="text-muted small ms-1">' + esc(t.type) + ' · ' + esc(t.size) + ' · ' + t.dpi + ' dpi</span></span></label>';
    }).join('');
  }

  // Chọn mẫu: giá trị theo WO đang mở (nếu có), không thì theo sản phẩm Viindoo cùng mã với mẫu
  async function loadContext(id) {
    try {
      const res = await api('/context', { templateId: id, wo: state.woData });
      if (!res.success) throw new Error(res.error);
      applyContext(res);
    } catch (err) {
      notyf.error(err.message);
    }
  }

  function applyContext(ctx) {
    // Giữ giá trị gõ tay ở bảng Giá trị trên tem khi đổi mẫu / bỏ WO (card 3 nằm ở state.input)
    const keep = {};
    state.vars.forEach(function (v) {
      if (v.source === 'manual' && String(v.value || '').trim()) keep[v.key.toUpperCase()] = v.value;
    });
    const sameProduct = state.template && state.template.defaultCode === ctx.template.defaultCode;
    state.template = ctx.template;
    state.tplLocked = true;
    state.product = ctx.product;
    state.vars = (ctx.variables || []).map(function (v) {
      const key = v.key.toUpperCase();
      if (v.source === 'manual' && keep[key]) v.value = keep[key];
      // Chỉ biến nhập tay (không có nguồn) sửa được: mở sẵn khi trống
      return Object.assign({}, v, { locked: v.source !== 'manual' || !!String(v.value || '').trim() });
    });
    // QTY theo sản phẩm (Viindoo / mẫu) khi đổi sản phẩm hoặc đang trống; Lot Code tự tính theo D/C
    const qty = findVar('QTY'), dc = findVar('DC'), po = findVar('PO');
    if (qty && (qty.source === 'template' || !sameProduct || !state.input.qty)) { state.input.qty = qty.value || ''; state.locks.qty = !!state.input.qty; }
    if (dc && dc.source === 'template') state.input.dc = dc.value;
    if (po && po.source === 'template') state.input.po = po.value;
    const warnings = ctx.warnings || [];
    el.tplWarn.classList.toggle('d-none', !warnings.length);
    el.tplWarn.innerHTML = warnings.map(esc).join('<br>');
    state.poInfo = null;
    state.poKey = '';
    renderTemplates();
    renderInputs();
    renderVars();
    renderRecent(ctx.recent || []);
    clearResult();
    preview.reset();
    loadPo();
  }

  function clearTemplate() {
    state.template = null;
    state.tplLocked = false;
    state.product = null;
    state.vars = [];
    state.poInfo = null;
    state.poKey = '';
    el.tplWarn.classList.add('d-none');
    renderTemplates();
    renderInputs();
    renderVars();
    renderRecent([]);
    preview.refresh();
    updatePrintState();
  }

  // ===== Thông tin in: PO, D/C, Lot, QTY, số thùng / pallet + pallet đang mở =====

  function findVar(key) {
    return state.vars.find(function (v) { return v.key.toUpperCase() === key; });
  }

  // Ô của card 3: input, ô khoá, biến tương ứng
  const FIELDS = {
    po: { input: el.po, varKey: 'PO', label: 'PO' },
    dc: { input: el.dc, varKey: 'DC', label: 'D/C' },
    lot: { input: el.lot, varKey: 'LOT_ID', label: 'Lot Code' },
    qty: { input: el.qty, varKey: 'QTY', label: 'QTY / thùng' },
    per: { input: el.per, label: 'số thùng / pallet' }
  };
  Object.keys(FIELDS).forEach(function (k) {
    FIELDS[k].group = el.inputs.querySelector('[data-lock-group="' + k + '"]');
    FIELDS[k].btn = el.inputs.querySelector('[data-lock-btn="' + k + '"]');
  });

  // D/C hiện dd/mm/yyyy (flatpickr: ô hiện altInput, ô gốc giữ yyyy-mm-dd), giống POP
  const datePicker = window.flatpickr ? flatpickr(el.dc, {
    dateFormat: 'Y-m-d', altInput: true, altFormat: 'd/m/Y', allowInput: false, disableMobile: true,
    locale: { firstDayOfWeek: 1 },
    onChange: function () { onFieldInput('dc'); },
    onClose: function () { autoLock('dc'); }
  }) : null;
  function dcInput() { return datePicker ? datePicker.altInput : el.dc; }

  function fieldInput(k) { return k === 'dc' ? dcInput() : FIELDS[k].input; }

  function renderInputs() {
    let any = false;
    el.inputs.querySelectorAll('[data-key]').forEach(function (box) {
      const on = !!findVar(box.dataset.key);
      box.classList.toggle('d-none', !on);
      if (on) any = true;
    });
    el.inputs.querySelectorAll('[data-po]').forEach(function (box) { box.classList.toggle('d-none', !state.template); });
    if (state.template) any = true;
    el.inputs.classList.toggle('d-none', !any);
    el.inputsEmpty.classList.toggle('d-none', any);
    el.inputsEmpty.textContent = 'Chọn mẫu tem để nhập thông tin';
    el.po.value = state.input.po;
    el.qty.value = state.input.qty;
    el.per.value = state.input.per;
    if (datePicker) datePicker.setDate(dcToDate(state.input.dc) || null, false, 'Y-m-d');
    else el.dc.value = dcToDate(state.input.dc);
    el.dcText.textContent = state.input.dc ? 'Trên tem: ' + state.input.dc : '';
    syncLot();
    el.qtyText.textContent = state.product && state.product.qtyPerCode ? 'Quy cách ' + state.product.qtyPerCode + ' pcs' : '';
    renderLocks();
    markInputs();
    renderPallet();
    renderPlan();
  }


  // Lot Code = mã tuần WWYY của D/C, giống POP (Excel WEEKNUM(ngày, 2): tuần bắt đầu thứ Hai, tuần 1 = tuần chứa 1/1). Server tính lại khi in
  function weekCode(dc) {
    const m = /^(\d{2})(\d{2})(\d{2})$/.exec(dc || '');
    if (!m) return '';
    const y = 2000 + +m[1];
    const dayOfYear = Math.round((Date.UTC(y, +m[2] - 1, +m[3]) - Date.UTC(y, 0, 1)) / 86400000) + 1;
    const jan1Offset = (new Date(Date.UTC(y, 0, 1)).getUTCDay() + 6) % 7; // thứ Hai = 0 … Chủ nhật = 6
    return String(Math.floor((dayOfYear - 1 + jan1Offset) / 7) + 1).padStart(2, '0') + m[1];
  }
  function syncLot() {
    state.input.lot = weekCode(state.input.dc);
    el.lot.value = state.input.lot;
    el.lotText.textContent = state.input.lot ? 'Tuần ' + state.input.lot.slice(0, 2) + ' năm 20' + state.input.lot.slice(2) + ', theo D/C' : 'Chọn D/C';
  }

  // Ô cố định (không mở khoá được): Lot Code theo D/C, giá trị lưu trong mẫu tem
  function fixedReason(k) {
    if (k === 'lot') return 'Lot Code tự tính theo D/C (mã tuần WWYY)';
    const f = FIELDS[k];
    const v = f.varKey && findVar(f.varKey);
    if (v && v.source === 'template') return 'Lấy từ mẫu tem';
    return '';
  }

  function renderLocks() {
    Object.keys(FIELDS).forEach(function (k) {
      const f = FIELDS[k], input = fieldInput(k);
      const fixed = fixedReason(k);
      const ro = state.locks[k] || !!fixed;
      input.readOnly = ro;
      input.classList.toggle('wi-locked', ro);
      input.tabIndex = ro ? -1 : 0;
      f.btn.disabled = !!fixed;
      f.btn.className = 'btn ' + (ro ? 'btn-label-secondary' : 'btn-label-warning');
      f.btn.innerHTML = '<i class="icon-base ti ' + (ro ? 'tabler-lock' : 'tabler-lock-open') + '"></i>';
      const text = fixed || (ro ? 'Mở khoá để sửa ' + f.label : 'Khoá ' + f.label);
      f.btn.title = text;
      f.btn.setAttribute('aria-label', text);
    });
    if (datePicker) {
      datePicker.set('clickOpens', !dcInput().readOnly);
      if (dcInput().readOnly) datePicker.close();
    }
  }

  function toggleLock(k) {
    const input = fieldInput(k);
    // Đang mở mà trống: không khoá (còn phải nhập)
    if (!state.locks[k] && !input.value.trim()) { input.focus(); return; }
    state.locks[k] = !state.locks[k];
    renderLocks();
    if (!state.locks[k]) {
      input.focus();
      if (k === 'dc') { if (datePicker) datePicker.open(); } else input.select();
    } else if (k === 'po') loadPo();
  }

  // Bấm ra ngoài ô (và nút ổ khoá) thì khoá lại nếu đã có giá trị. PO khoá lại thì đọc lệnh in của PO
  function autoLock(k) {
    setTimeout(function () {
      if (k === 'dc' && datePicker && datePicker.isOpen) return;
      if (FIELDS[k].group.contains(document.activeElement) || state.locks[k] || !fieldInput(k).value.trim()) return;
      state.locks[k] = true;
      renderLocks();
      if (k === 'po') loadPo();
    }, 0);
  }

  function onFieldInput(k) {
    let value = k === 'dc' ? dateToDc(el.dc.value) : FIELDS[k].input.value;
    // Số: chỉ giữ chữ số
    if (k === 'qty' || k === 'per') {
      const digits = value.replace(/\D+/g, '');
      if (digits !== value) FIELDS[k].input.value = digits;
      value = digits;
    } else value = value.trim();
    state.input[k] = value;
    if (k === 'dc') { el.dcText.textContent = value ? 'Trên tem: ' + value : ''; syncLot(); }
    if (k === 'po') { state.poInfo = null; state.poKey = ''; }
    markInputs();
    renderPallet();
    renderPlan();
    changed();
  }

  function markInputs() {
    Object.keys(FIELDS).forEach(function (k) {
      const f = FIELDS[k];
      const shown = f.varKey ? !!findVar(f.varKey) : !!state.template;
      fieldInput(k).classList.toggle('is-invalid', shown && !state.input[k]);
    });
  }

  // PO + mã SP: pallet đang mở, số thùng / pallet lần trước (tự điền khi đổi PO), số thùng đã in
  // quiet = sau khi In / chốt pallet: không xoá kết quả in đang hiện
  let poNo = 0;
  async function loadPo(quiet) {
    const done = function () { if (quiet) return generate(); changed(); };
    if (!state.template || !state.input.po) { state.poInfo = null; renderInputs(); return done(); }
    const key = state.template.defaultCode + '|' + state.input.po;
    const myNo = ++poNo;
    try {
      const res = await api('/po?code=' + encodeURIComponent(state.template.defaultCode) + '&po=' + encodeURIComponent(state.input.po));
      if (myNo !== poNo) return;
      if (!res.success) throw new Error(res.error);
      applyPo(res.info, key);
    } catch (err) {
      notyf.error(err.message);
    }
    renderInputs();
    return done();
  }

  function applyPo(info, key) {
    const changedPo = state.poKey !== key;
    state.poInfo = info || null;
    state.poKey = key || '';
    if (!info || !changedPo) return;
    // PO đã in: số thùng / pallet theo pallet đang mở (hoặc lần trước)
    if (info.capacity && (info.pallet || !state.input.per)) { state.input.per = String(info.capacity); state.locks.per = true; }
  }

  // Thùng lần in này: nhập số pcs thì ⌈pcs / QTY⌉ thùng (thùng cuối lẻ), không thì ô Số thùng × QTY
  function plan() {
    const pcs = parseInt(el.pcs.value, 10), qty = parseInt(state.input.qty, 10);
    if (!(pcs > 0)) return { byPcs: false, total: clampInput(el.cartons, MAX_CARTONS), qty: qty || 0, last: qty || 0 };
    if (!(qty > 0)) return { byPcs: true, total: 0, qty: 0, last: 0, pcs: pcs };
    const total = Math.ceil(pcs / qty);
    return { byPcs: true, total: total, qty: qty, last: pcs - (total - 1) * qty, pcs: pcs };
  }

  // "4 thùng (3 thùng × 2000 + 1 thùng lẻ 400)"
  function cartonsText(p) {
    if (p.last === p.qty) return p.total + ' thùng × ' + p.qty;
    return p.total + ' thùng (' + (p.total > 1 ? (p.total - 1) + ' thùng × ' + p.qty + ' + ' : '') + '1 thùng lẻ ' + p.last + ')';
  }

  function renderPlan() {
    const p = plan();
    el.cartons.readOnly = p.byPcs;
    el.cartons.classList.toggle('wi-locked', p.byPcs);
    el.cartonsMinus.disabled = el.cartonsPlus.disabled = p.byPcs;
    if (p.byPcs && p.total) el.cartons.value = p.total;
    if (!p.byPcs || !p.total) { el.plan.innerHTML = ''; return; }
    el.plan.innerHTML = '<i class="icon-base ti tabler-box me-1"></i><b>' + p.pcs + ' pcs = ' + esc(cartonsText(p)) + '</b>' +
      (p.total > MAX_CARTONS ? ' <span class="text-danger">· tối đa ' + MAX_CARTONS + ' thùng / lần In</span>' : '');
  }

  // Pallet đang mở của PO (đủ số thùng / pallet thì lần In tự sang pallet mới) + nút Pallet mới (chốt sớm, bấm 2 lần)
  function renderPallet() {
    if (!state.template) { el.pallet.innerHTML = ''; return; }
    if (!state.input.po) { el.pallet.innerHTML = '<span class="text-muted">Nhập PO: PO đã in trước đây tự điền số thùng / pallet.</span>'; return; }
    const info = state.poInfo;
    if (!info) { el.pallet.innerHTML = '<span class="text-muted">Đang đọc PO...</span>'; return; }
    const per = parseInt(state.input.per, 10);
    const done = info.printed ? ' · PO đã in <b>' + info.printed + '</b> thùng (' + info.printedPcs + ' pcs) trên ' + info.pallets + ' pallet' : '';
    const p = info.pallet;
    if (!p) {
      el.pallet.innerHTML = '<i class="icon-base ti tabler-stack-2 me-1"></i>Chưa có pallet đang mở: lần In tới tạo pallet mới' + done + '.';
      return;
    }
    const full = p.cartons >= (per || p.capacity);
    el.pallet.innerHTML = '<div class="d-flex flex-wrap align-items-center gap-2">' +
      '<span><i class="icon-base ti tabler-stack-2 me-1"></i>Pallet đang mở <b>' + esc(p.palletId) + '</b> · <b>' + p.cartons + ' / ' + (per || p.capacity) + '</b> thùng' +
        (full ? ' (đủ: thùng tới sang pallet mới)' : '') + (per && per !== p.capacity ? ' <span class="text-warning">· đổi từ ' + p.capacity + ' thùng / pallet</span>' : '') + done + '</span>' +
      '<button type="button" class="btn btn-sm ms-auto ' + (state.closeArmed ? 'btn-danger' : 'btn-label-primary') + '" data-close-pallet title="Chốt pallet này (chưa đủ cũng được), thùng in sau sang pallet mới">' +
        '<i class="icon-base ti tabler-square-plus me-1"></i>' + (state.closeArmed ? 'Bấm lần nữa để chốt ' + esc(p.palletId) : 'Pallet mới') + '</button></div>';
  }

  async function closePallet() {
    const p = state.poInfo && state.poInfo.pallet;
    if (!p || state.printing || job.active) return;
    if (!state.employee) { notyf.error('Nhập mã nhân viên trước.'); el.emp.focus(); return; }
    if (!state.closeArmed) {
      state.closeArmed = setTimeout(function () { state.closeArmed = null; renderPallet(); }, 3000);
      renderPallet();
      return;
    }
    clearTimeout(state.closeArmed);
    state.closeArmed = null;
    try {
      const res = await api('/pallet/close', { code: state.template.defaultCode, po: state.input.po, palletId: p.palletId, employeeCode: state.employee.code });
      if (!res.success) throw new Error(res.error);
      notyf.success('Đã chốt pallet ' + res.closed + ' (' + res.cartons + ' thùng)');
      state.poInfo = res.info;
    } catch (err) {
      notyf.error(err.message);
      await loadPo(true);
    }
    renderPallet();
    generate();
  }

  // yyMMdd <-> yyyy-MM-dd (ô chọn ngày)
  function dcToDate(dc) {
    return /^\d{6}$/.test(dc || '') ? '20' + dc.slice(0, 2) + '-' + dc.slice(2, 4) + '-' + dc.slice(4, 6) : '';
  }
  function dateToDc(d) {
    return /^\d{4}-\d{2}-\d{2}$/.test(d || '') ? d.slice(2, 4) + d.slice(5, 7) + d.slice(8, 10) : '';
  }
  function todayDc() {
    const d = new Date(), p = function (n) { return String(n).padStart(2, '0'); };
    return String(d.getFullYear()).slice(2) + p(d.getMonth() + 1) + p(d.getDate());
  }

  // ===== Giá trị trên tem =====

  const EMPTY_ROW = function (text) { return '<tr><td colspan="3" class="text-muted small text-center py-3">' + esc(text) + '</td></tr>'; };

  // Bảng Biến · Giá trị · Lấy từ. Giá trị từ mẫu / Viindoo / tự sinh luôn khoá (sửa ở Quản trị → Mẫu tem); biến không có nguồn nhập tay (ổ khoá)
  function renderVars() {
    if (!state.template) { el.vars.innerHTML = EMPTY_ROW('Chọn mẫu tem để hiện các giá trị'); return; }
    const list = state.vars.filter(function (v) { return INPUT_KEYS.indexOf(v.key.toUpperCase()) < 0; });
    if (!list.length) { el.vars.innerHTML = EMPTY_ROW('Mẫu tem không có biến khác'); return; }
    el.vars.innerHTML = list.map(function (v) {
      const i = state.vars.indexOf(v);
      const src = SOURCE_LABEL[v.source] || ['secondary', v.source];
      const name = '<td><div class="wi-var-name">' + esc(v.label) + '</div><div class="wi-var-key">{' + esc(v.key) + '}</div></td>';
      const badge = '<td><span class="badge bg-label-' + src[0] + '">' + src[1] + '</span></td>';
      // QR: luôn tự ghép, không sửa
      if (v.key.toUpperCase() === 'QR') return '<tr>' + name + '<td><div class="wi-qr" data-qr>' + esc(v.value) + '</div></td>' + badge + '</tr>';
      const missing = isMissing(v);
      const editable = v.source === 'manual';
      const open = editable && !v.locked;
      const lockText = !editable ? (v.source === 'auto' ? 'Toast tự sinh' : 'Sửa ở Quản trị → Mẫu tem') : open ? 'Khoá lại {' + v.key + '}' : 'Mở khoá để sửa {' + v.key + '}';
      return '<tr>' + name +
        '<td><div class="input-group input-group-sm' + (missing ? ' has-validation' : '') + '">' +
          '<input type="text" class="form-control' + (missing ? ' is-invalid' : '') + (open ? '' : ' wi-locked') + '" data-index="' + i + '" value="' + esc(v.value) + '"' +
          (missing ? ' placeholder="' + (v.source === 'auto' ? 'Nhập đủ PO, D/C' : 'Thiếu') + '"' : '') + (open ? '' : ' readonly tabindex="-1"') +
          ' aria-label="' + esc(v.label) + '" />' +
          '<button type="button" class="btn ' + (open ? 'btn-label-warning' : 'btn-label-secondary') + '" data-lock="' + i + '"' + (editable ? '' : ' disabled') +
            ' aria-label="' + esc(lockText) + '" title="' + esc(lockText) + '">' +
            '<i class="icon-base ti ' + (open ? 'tabler-lock-open' : 'tabler-lock') + '"></i></button>' +
        '</div></td>' + badge + '</tr>';
    }).join('');
  }

  // Cập nhật giá trị tự sinh trên màn mà không vẽ lại (giữ con trỏ đang gõ)
  function refreshAutoValues() {
    el.vars.querySelectorAll('input[data-index]').forEach(function (input) {
      const v = state.vars[input.dataset.index];
      if (v.source === 'auto') input.value = v.value;
      input.classList.toggle('is-invalid', isMissing(v));
    });
    const qr = findVar('QR'), box = el.vars.querySelector('[data-qr]');
    if (qr && box) box.textContent = qr.value;
  }

  function onVarInput(e) {
    const i = e.target.dataset.index;
    if (i === undefined) return;
    state.vars[i].value = e.target.value;
    e.target.classList.toggle('is-invalid', isMissing(state.vars[i]));
    changed();
  }

  function onVarLock(e) {
    const btn = e.target.closest('[data-lock]');
    if (!btn || btn.disabled) return;
    const v = state.vars[btn.dataset.lock];
    if (v.source !== 'manual') return;
    v.locked = !v.locked;
    renderVars();
    if (!v.locked) {
      const input = el.vars.querySelector('input[data-index="' + btn.dataset.lock + '"]');
      if (input) { input.focus(); input.select(); }
    }
  }

  // Giá trị gửi server: card 3 theo state.input (LOT_ID = mã tuần của D/C, server tính lại), Carton / Pallet ID / QR trống (server tự sinh)
  function values() {
    const map = {};
    const byKey = { PO: state.input.po, DC: state.input.dc, LOT_ID: state.input.lot, QTY: state.input.qty };
    state.vars.forEach(function (v) {
      const key = v.key.toUpperCase();
      map[v.key] = AUTO_KEYS.indexOf(key) >= 0 ? '' : Object.prototype.hasOwnProperty.call(byKey, key) ? byKey[key] : String(v.value || '').trim();
    });
    return map;
  }

  function printForm() {
    const p = plan();
    return { cartonsPerPallet: parseInt(state.input.per, 10) || null, pcs: p.byPcs ? p.pcs : null };
  }

  let genTimer = null;
  function changed() {
    clearResult();
    updatePrintState();
    clearTimeout(genTimer);
    genTimer = setTimeout(generate, 250);
  }

  // Carton ID / Pallet ID / QR của thùng kế tiếp rồi vẽ xem trước. Nhiều lần gọi chồng nhau: chỉ dùng kết quả lần mới nhất
  let genNo = 0;
  async function generate() {
    if (!state.template) { preview.refresh(); updatePrintState(); return; }
    const myNo = ++genNo;
    try {
      const res = await api('/generate', Object.assign({ templateId: state.template.id, values: values() }, printForm()));
      if (myNo !== genNo) return;
      if (!res.success) throw new Error(res.error);
      Object.keys(res.values || {}).forEach(function (key) {
        const v = findVar(key.toUpperCase());
        if (v) v.value = res.values[key];
      });
      // Card 3 → biến (xem trước điền đúng giá trị đang nhập). QTY / Lot: server trả QTY thùng đầu + Lot đủ, không có thì theo ô nhập
      const byKey = { PO: state.input.po, DC: state.input.dc };
      if (!res.values || res.values.QTY == null) byKey.QTY = state.input.qty;
      if (!res.values || res.values.LOT_ID == null) byKey.LOT_ID = state.input.lot;
      Object.keys(byKey).forEach(function (k) { const v = findVar(k); if (v) v.value = byKey[k]; });
      refreshAutoValues();
    } catch (err) {
      notyf.error(err.message);
    }
    preview.refresh();
    updatePrintState();
  }

  // Mọi biến đều bắt buộc (kể cả biến khai báo Optional): thiếu thì không in
  function isMissing(v) { return !String(v.value || '').trim(); }
  function missing() {
    const list = [];
    Object.keys(FIELDS).forEach(function (k) {
      const f = FIELDS[k];
      const needed = f.varKey ? !!findVar(f.varKey) : true;
      if (needed && !state.input[k]) list.push({ label: f.label.charAt(0).toUpperCase() + f.label.slice(1) });
    });
    state.vars.forEach(function (v) {
      const key = v.key.toUpperCase();
      if (INPUT_KEYS.indexOf(key) < 0 && AUTO_KEYS.indexOf(key) < 0 && isMissing(v)) list.push(v);
    });
    return list;
  }

  // ===== Xem trước =====

  const preview = ZplPreview.create('wi-preview', {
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

  function clampInput(input, max) {
    const n = parseInt(input.value, 10);
    return Math.min(Math.max(isNaN(n) ? 1 : n, 1), max);
  }
  function cartons() { return plan().total; }
  function copies() { return clampInput(el.copies, MAX_COPIES); }

  function updatePrintState() {
    const miss = state.template ? missing() : [];
    const p = plan();
    let hint = '';
    if (job.active) hint = 'Máy in đang in lô trước: chờ xong, hoặc Huỷ / Bỏ theo dõi.';
    else if (!state.employee) hint = 'Nhập mã nhân viên trước khi in.';
    else if (!state.template) hint = 'Chọn mẫu tem (hoặc mở WO để tự chọn).';
    else if (miss.length) hint = 'Còn thiếu: ' + miss.map(function (v) { return v.label; }).join(', ') + '.';
    else if (p.byPcs && !p.total) hint = 'Nhập QTY / thùng để chia số pcs thành thùng.';
    else if (p.total > MAX_CARTONS) hint = 'Mỗi lần In tối đa ' + MAX_CARTONS + ' thùng: giảm số pcs.';
    else if (!printerConfig.current()) hint = 'Chưa chọn máy in.';
    el.print.disabled = !!hint || state.printing;
    el.print.innerHTML = state.printing ? el.print.innerHTML
      : '<i class="icon-base ti tabler-printer me-2"></i>In ' + (p.total || '') + ' thùng' + (copies() > 1 ? ' × ' + copies() + ' bản' : '');
    el.hint.className = hint ? (state.template && !job.active ? 'alert alert-warning mb-0 py-2 small' : 'small text-muted') : 'd-none';
    el.hint.innerHTML = hint ? '<i class="icon-base ti tabler-alert-triangle me-1"></i>' + esc(hint) : '';
  }

  async function print() {
    if (el.print.disabled) return;
    const n = cartons(), c = copies();
    state.printing = true;
    setBusy(el.print, true, 'Đang in...');
    updatePrintState();
    clearResult();
    try {
      const res = await api('/print', Object.assign({
        templateId: state.template.id, wo: state.wo && state.wo.name, values: values(), cartons: n, copies: c,
        printer: printerConfig.config(), employeeCode: state.employee.code
      }, printForm()));
      if (res.po) applyPo(res.po, state.template.defaultCode + '|' + state.input.po);
      const printed = await deliver(res);
      const ids = res.cartonIds || [];
      const range = ids.length > 1 ? ids[0] + ' → ' + ids[ids.length - 1] : ids[0] || '';
      // Server TCP: máy in trả được trạng thái -> theo dõi Đã in x / n thùng
      const track = printerConfig.config().mode === 'server' && (res.logIds || []).length > 0;
      showResult('success', 'tabler-circle-check', (track ? 'Đã gửi ' : 'Đã in ') + ids.length + ' thùng' + (c > 1 ? ' × ' + c + ' bản' : '') + ' · ' + range,
        'Pallet ' + (res.palletIds || []).join(', ') + ' · ' + (printed.target || printed.printerName || '') + ' · ' + new Date().toLocaleTimeString('vi-VN'));
      notyf.success(track ? 'Đã gửi lệnh in' : 'Đã in tem');
      el.pcs.value = '';
      el.cartons.value = 1;
      el.copies.value = 1;
      renderPlan();
      if (track) startJob(res.logIds, ids.length, res.qtys || []);
    } catch (err) {
      showResult('danger', 'tabler-circle-x', 'Không in được', err.message);
    } finally {
      state.printing = false;
      setBusy(el.print, false, '');
      updatePrintState();
      await loadRecent();
      await loadPo(true);
    }
  }

  // Kết quả api print / reprint: lỗi thì báo; HTTP trực tiếp / qua Node thì trình duyệt gửi rồi báo lại kết quả để ghi vào log
  async function deliver(res) {
    if (!res.success) {
      if (res.field === 'employee') changeEmployee();
      const k = { PO: 'po', DC: 'dc', LOT_ID: 'lot', QTY: 'qty', PER_PALLET: 'per' }[res.field];
      if (k) { state.locks[k] = false; renderLocks(); fieldInput(k).classList.add('is-invalid'); }
      if (res.field === 'pcs') el.pcs.classList.add('is-invalid');
      if (res.po) applyPo(res.po, state.poKey);
      throw new Error(res.error);
    }
    const printed = res.printed || {};
    if (printed.agent) {
      try {
        await printerConfig.send(printed.agent);
        await api('/log/result', { ids: res.logIds || [], ok: true });
      } catch (err) {
        await api('/log/result', { ids: res.logIds || [], ok: false, error: err.message }).catch(function () { /* bỏ qua */ });
        throw new Error('Chưa in được (các Carton ID vừa cấp đã huỷ, lần In sau cấp ID mới): ' + err.message);
      }
    }
    return printed;
  }

  // In lại đúng thùng đã in (cùng Carton ID, giá trị đã lưu), số bản theo ô Bản / thùng, máy in đang chọn, ghi log
  async function reprint(id, btn) {
    if (state.printing) return;
    if (!state.employee) { notyf.error('Nhập mã nhân viên trước khi in.'); el.emp.focus(); return; }
    if (!printerConfig.current()) { notyf.error('Chưa chọn máy in.'); return; }
    const n = copies();
    state.printing = true;
    updatePrintState();
    if (btn) btn.disabled = true;
    clearResult();
    try {
      const res = await api('/log/' + id + '/reprint', { copies: n, printer: printerConfig.config(), employeeCode: state.employee.code });
      const printed = await deliver(res);
      const carton = (res.cartonIds || [])[0] || '';
      showResult('success', 'tabler-circle-check', 'Đã in lại ' + n + ' bản · ' + carton,
        (printed.target || printed.printerName || '') + ' · ' + new Date().toLocaleTimeString('vi-VN'));
      notyf.success('Đã in lại ' + carton);
    } catch (err) {
      showResult('danger', 'tabler-circle-x', 'Không in lại được', err.message);
    } finally {
      state.printing = false;
      updatePrintState();
      await loadRecent();
    }
  }

  // ===== Tiến độ lô đang in (Server TCP) =====
  // Hỏi trạng thái máy in mỗi giây (~HS): mỗi thùng 1 format, đã in = n − số format còn trong bộ đệm. Xong = 2 lần liền không còn format / tem
  // và không tạm dừng. Huỷ: server dừng, đếm, xoá bộ đệm, thùng chưa in: ID bỏ -> In nốt phần còn lại (ID mới, đúng QTY các thùng chưa in).

  const job = { active: false, state: '', ids: [], qtys: [], total: 0, printed: 0, started: false, zeroPolls: 0, errors: 0, paused: false, problem: '', message: '', target: null, timer: null, cancelArmed: null, busy: false };

  function startJob(ids, total, qtys) {
    clearTimeout(job.timer);
    Object.assign(job, { active: true, state: 'running', ids: ids, qtys: qtys, total: total, printed: 0, started: false, zeroPolls: 0, errors: 0, paused: false, problem: '', message: '', target: printerConfig.config(), busy: false });
    el.job.innerHTML = ''; // thanh mới bắt đầu từ 0
    renderJob();
    updatePrintState();
    job.timer = setTimeout(pollJob, 1200);
  }

  async function pollJob() {
    if (!job.active) return;
    try {
      const r = await api('/printer/status', job.target);
      if (!r.success) throw new Error(r.error);
      job.errors = 0;
      job.message = '';
      job.paused = !!r.paused;
      job.problem = r.paperOut ? 'Hết giấy' : r.headUp ? 'Đang mở nắp đầu in' : r.ribbonOut ? 'Hết ribbon' : '';
      if (r.remaining > 0 || r.formats > 0) {
        job.started = true;
        job.printed = Math.max(Math.min(job.total - r.formats - (r.remaining > 0 ? 1 : 0), job.total), job.printed, 0);
      }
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
    if (state.template && state.input.po) loadPo(true);
  }

  async function jobAction(action) {
    if (job.busy) return;
    if (action === 'close') { job.state = ''; renderJob(); return; }
    if (action === 'untrack') { finishJob('untracked'); return; }
    if (action === 'rest') {
      const rest = job.total - job.printed;
      // Đúng QTY các thùng chưa in (thùng lẻ ở cuối): số pcs = tổng QTY của chúng → chia lại ra đúng các thùng đó
      const left = job.qtys.slice(job.printed);
      const pcs = left.length === rest && left.every(function (q) { return q > 0; }) ? left.reduce(function (a, b) { return a + b; }, 0) : 0;
      job.state = '';
      renderJob();
      el.pcs.value = pcs || '';
      el.cartons.value = Math.min(Math.max(rest, 1), MAX_CARTONS);
      renderPlan();
      updatePrintState();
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
        const r = await api('/job/cancel', { ids: job.ids, printer: job.target });
        if (!r.success) throw new Error(r.error);
        job.printed = r.printed;
        job.busy = false;
        finishJob('cancelled');
        notyf.success('Đã huỷ: in ' + r.printed + '/' + r.total + ' thùng');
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
      if (job.state === 'cancelled' && rest > 0) buttons += btn('rest', 'btn-primary', 'tabler-printer', 'In nốt ' + rest + ' thùng còn lại', !state.template);
      buttons += btn('close', 'btn-label-secondary ms-auto', 'tabler-x', 'Đóng');
    }
    // Khung dựng 1 lần, mỗi lần hỏi máy in chỉ đổi số / độ rộng: thanh tăng dần có hiệu ứng (giống POP / thanh box ở trạm)
    if (!el.job.firstChild) {
      el.job.innerHTML = '<div class="wi-job">' +
        '<div class="d-flex justify-content-between align-items-center gap-2">' +
          '<span class="fw-medium text-heading wi-job-count"></span><span class="badge wi-job-badge"></span></div>' +
        '<div class="progress mt-2" style="height: 14px;"><div class="progress-bar wi-job-bar" role="progressbar" style="width: 0%" aria-valuemin="0" aria-valuemax="100"></div></div>' +
        '<div class="small mt-1 wi-job-msg"></div>' +
        '<div class="d-flex flex-wrap gap-2 mt-2 wi-job-buttons"></div></div>';
    }
    const q = function (c) { return el.job.querySelector(c); };
    const running = job.active && !job.paused;
    q('.wi-job-count').textContent = 'Đã in ' + job.printed + ' / ' + job.total + ' thùng';
    q('.wi-job-badge').className = 'badge wi-job-badge bg-label-' + badge[0];
    q('.wi-job-badge').textContent = badge[1];
    const barEl = q('.wi-job-bar');
    barEl.className = 'progress-bar wi-job-bar ' + bar + (running ? ' progress-bar-striped progress-bar-animated' : '');
    requestAnimationFrame(function () { barEl.style.width = pct + '%'; });
    barEl.setAttribute('aria-valuenow', pct);
    const msg = job.message || (job.state === 'lost' ? 'Xem trực tiếp trên máy in.'
      : job.state === 'cancelled' ? 'Thùng chưa in: Carton ID đã huỷ (In nốt cấp ID mới). Thùng đang in dở tính là đã in: thiếu tem thì In lại.' : '');
    q('.wi-job-msg').className = 'small mt-1 wi-job-msg ' + (job.message ? 'text-danger' : 'text-muted') + (msg ? '' : ' d-none');
    q('.wi-job-msg').textContent = msg;
    q('.wi-job-buttons').innerHTML = buttons;
  }

  // ===== Đã in gần đây =====

  async function loadRecent() {
    if (!state.template) return;
    try {
      const res = await api('/recent?code=' + encodeURIComponent(state.template.defaultCode));
      renderRecent(res.recent || []);
    } catch (err) { /* không quan trọng */ }
  }

  function renderRecent(list) {
    el.recentCode.textContent = state.template ? '· ' + state.template.defaultCode : '';
    if (!list.length) { el.recent.innerHTML = '<tr><td colspan="9" class="text-center text-muted py-3">Chưa có</td></tr>'; return; }
    el.recent.innerHTML = list.map(function (l) {
      const status = l.status === 'Printed' ? '<span class="badge bg-label-success">' + (l.reprintOfId ? 'In lại' : 'Đã in') + '</span>'
        : l.status === 'Error' ? '<span class="badge bg-label-danger" title="' + esc(l.printError) + '">Lỗi (ID bỏ)</span>'
          : l.status === 'Cancelled' ? '<span class="badge bg-label-secondary" title="' + esc(l.printError) + '">Huỷ (ID bỏ)</span>'
            : '<span class="badge bg-label-warning">Chờ kết quả</span>';
      const canReprint = l.status === 'Printed' || l.status === 'Pending';
      const tip = (l.po ? 'PO ' + l.po : '') + (l.woName ? ' · ' + l.woName : '') + (l.printTarget ? ' · ' + l.printTarget : '');
      const menu = canReprint ? '<button type="button" class="btn btn-sm btn-label-primary text-nowrap" data-reprint="' + l.id + '" title="In lại đúng thùng này (cùng Carton ID), số bản theo ô Bản / thùng">' +
        '<i class="icon-base ti tabler-printer me-1"></i>In lại</button>' : '';
      return '<tr class="' + (l.reprintOfId ? 'wi-reprint' : '') + '" title="' + esc(tip) + '">' +
        '<td class="text-nowrap">' + esc(formatTime(l.printedAt)) + '</td>' +
        '<td class="text-nowrap fw-medium">' + (l.reprintOfId ? '<i class="icon-base ti tabler-repeat me-1" title="In lại"></i>' : '') + esc(l.cartonId || '—') + '</td>' +
        '<td class="text-nowrap">' + esc(l.palletId || '—') + '</td>' +
        '<td class="text-nowrap">' + esc(l.lotCode || '—') + '</td>' +
        '<td class="text-end">' + esc(l.qty == null ? '' : l.qty) + '</td>' +
        '<td class="text-end">' + esc(l.copies) + '</td>' +
        '<td class="text-nowrap" title="' + esc(l.employeeName) + '">' + esc(l.employeeCode) + '</td>' +
        '<td>' + status + '</td>' +
        '<td class="text-end">' + menu + '</td></tr>';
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
  el.tplToggle.addEventListener('click', function () { showTemplateSearch(true); el.tplToggle.classList.add('d-none'); el.tplQ.focus(); });
  el.tplLock.addEventListener('click', toggleTplLock);
  el.tpls.addEventListener('change', function (e) { if (e.target.name === 'wi-tpl') loadContext(parseInt(e.target.value, 10)); });
  el.recent.addEventListener('click', function (e) { const b = e.target.closest('[data-reprint]'); if (b) reprint(b.dataset.reprint, b); });
  ['po', 'qty', 'per'].forEach(function (k) {
    FIELDS[k].input.addEventListener('input', function () { onFieldInput(k); });
    FIELDS[k].input.addEventListener('keydown', function (e) { if (e.key === 'Enter') { e.preventDefault(); FIELDS[k].input.blur(); } });
  });
  Object.keys(FIELDS).forEach(function (k) {
    FIELDS[k].btn.addEventListener('click', function () { toggleLock(k); });
    FIELDS[k].group.addEventListener('focusout', function () { autoLock(k); });
  });
  el.vars.addEventListener('input', onVarInput);
  el.vars.addEventListener('click', onVarLock);
  el.cartonsMinus.addEventListener('click', function () { el.cartons.value = Math.max(cartons() - 1, 1); updatePrintState(); });
  el.cartonsPlus.addEventListener('click', function () { el.cartons.value = Math.min(cartons() + 1, MAX_CARTONS); updatePrintState(); });
  el.cartons.addEventListener('change', function () { el.cartons.value = cartons(); updatePrintState(); });
  // Số pcs: chỉ chữ số, đổi thì tính lại số thùng + xem trước QTY thùng đầu
  el.pcs.addEventListener('input', function () {
    const digits = el.pcs.value.replace(/\D+/g, '');
    if (digits !== el.pcs.value) el.pcs.value = digits;
    el.pcs.classList.remove('is-invalid');
    if (!digits) el.cartons.value = 1;
    renderPlan();
    changed();
  });
  el.pallet.addEventListener('click', function (e) { if (e.target.closest('[data-close-pallet]')) closePallet(); });
  el.copiesMinus.addEventListener('click', function () { el.copies.value = Math.max(copies() - 1, 1); updatePrintState(); });
  el.copiesPlus.addEventListener('click', function () { el.copies.value = Math.min(copies() + 1, MAX_COPIES); updatePrintState(); });
  el.copies.addEventListener('change', function () { el.copies.value = copies(); updatePrintState(); });
  el.print.addEventListener('click', print);
  el.configOpen.addEventListener('click', printerConfig.open);
  el.job.addEventListener('click', function (e) { const b = e.target.closest('[data-job]'); if (b) jobAction(b.dataset.job); });
  window.addEventListener('beforeunload', function (e) {
    if (!job.active) return;
    e.preventDefault();
    e.returnValue = '';
  });

  renderEmployee();
  renderPrinter();
  renderInputs();
  loadTemplates();
  (state.employee ? el.wo : el.emp).focus();
})();
