/**
 * Modal "Cấu hình máy in" dùng chung (Shared/_PrinterConfigModal.cshtml): màn In tem /admin/print và màn công nhân /toast.
 * Phương thức: Server TCP (server gửi ZPL tới IP), HTTP trực tiếp (trình duyệt POST thẳng http://IP/pstprnt của máy in Zebra, không cần agent;
 * không đọc được trả lời nên chỉ biết đã gửi tới được máy in; trang https phải cho phép "Nội dung không an toàn"),
 * TCP qua Node / USB qua Node (trình duyệt gửi ZPL tới agent localhost:8021).
 * Cấu hình { mode, source, printerId, ip, port, usbName, dpi } lưu localStorage toast.print.config: 2 màn trên cùng máy dùng chung.
 * dpi (300 / 600) chỉ cho máy nhập tay / USB; máy trong danh sách lấy DPI ở màn Máy in (trống = 300). current().dpi = DPI máy in đang dùng.
 *
 *   const pc = ToastPrinterConfig.create({ printers, agentUrl, testConnection(body) => Promise<{success, error, elapsedMs}>,
 *                                          notifyError(msg), onSave(config), noDefault });
 *   noDefault: chưa lưu cấu hình thì không tự chọn máy đầu danh sách (màn công nhân bắt chọn rõ ràng).
 *   pc.config()   cấu hình đang dùng      pc.current()   máy in đang dùng { id?, name, ip?, port?, detail } hoặc null
 *   pc.open()     mở modal                pc.summaryHtml(c?) thẻ tên + chi tiết + phương thức (c = cấu hình khác, mặc định cấu hình đang dùng)
 *   pc.pick(c, onPick)  mở modal từ cấu hình c, "Dùng máy in này" gọi onPick(cấu hình mới) mà không lưu / không đổi cấu hình đang dùng
 *                 (in tay ở trạm: đổi máy in chỉ cho lần in đó)   pc.current(c?) máy in của cấu hình c
 *   pc.agent(path, options)               gọi agent     pc.send(job) gửi việc in { path, zpl, printerIp, printerPort, printerName, fallback? }
 *   pc.job(zpl)   việc in theo máy in đang chọn (HTTP / agent); Server TCP = null (server tự in)
 *   send: path /pstprnt = HTTP thẳng tới máy in; không tới được máy in mà có fallback (việc in agent) thì gửi fallback;
 *   quá giờ chờ thì lỗi có uncertain = true (máy in có thể đã nhận: không tự gửi lại để khỏi in đôi).
 */
(function () {
  'use strict';

  const CONFIG_STORAGE_KEY = 'toast.print.config';
  const AGENT_TIMEOUT_MS = 8000;
  const HTTP_TIMEOUT_MS = 10000;
  const IPV4 = /^((25[0-5]|2[0-4]\d|1?\d?\d)\.){3}(25[0-5]|2[0-4]\d|1?\d?\d)$/;
  const MODE_LABEL = { server: 'Server TCP', http: 'HTTP trực tiếp', node: 'TCP qua Node', usb: 'USB qua Node' };

  function esc(s) {
    return String(s == null ? '' : s)
      .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;').replace(/'/g, '&#39;');
  }

  function create(opts) {
    const printers = opts.printers || [];
    const agentUrl = opts.agentUrl || 'http://localhost:8021';
    const notifyError = opts.notifyError || function (m) { window.alert(m); };
    const $ = function (id) { return document.getElementById(id); };
    const el = {
      modal: $('lp-config-modal'), modes: document.querySelectorAll('#lp-config-modal [data-mode]'),
      agent: $('lp-agent'), agentUrl: $('lp-agent-url'), agentStatus: $('lp-agent-status'),
      tcpBlock: $('lp-tcp-block'), srcList: $('lp-src-list'), srcManual: $('lp-src-manual'),
      srcListBlock: $('lp-src-list-block'), srcManualBlock: $('lp-src-manual-block'),
      printer: $('lp-printer'), printerBtn: $('lp-printer-btn'), printerMenu: $('lp-printer-menu'), ip: $('lp-ip'), port: $('lp-port'),
      dpiBlock: $('lp-dpi-block'), dpi: $('lp-dpi'),
      usbBlock: $('lp-usb-block'), usb: $('lp-usb'), usbRefresh: $('lp-usb-refresh'), usbStatus: $('lp-usb-status'),
      portBlock: $('lp-port-block'), testBlock: $('lp-test-block'), test: $('lp-test'), testResult: $('lp-test-result'),
      configSave: $('lp-config-save'), title: $('lp-config-title')
    };
    const modal = new bootstrap.Modal(el.modal);
    let config = loadConfig();
    let draftMode = config.mode;
    // Đang chọn máy in tạm (pick): { onPick } ; null = sửa cấu hình đang dùng
    let picking = null;
    const TITLE = el.title.textContent, SAVE_HTML = el.configSave.innerHTML;

    function loadConfig() {
      const fallback = { mode: 'server', source: 'list', printerId: printers.length && !opts.noDefault ? printers[0].id : '', ip: '', port: 9100, usbName: '', dpi: 300 };
      try {
        const saved = JSON.parse(localStorage.getItem(CONFIG_STORAGE_KEY) || 'null');
        return saved ? Object.assign(fallback, saved) : fallback;
      } catch (e) {
        return fallback;
      }
    }

    function saveConfig() {
      try { localStorage.setItem(CONFIG_STORAGE_KEY, JSON.stringify(config)); } catch (e) { /* trình duyệt chặn: chỉ dùng trong phiên này */ }
    }

    // Máy in thực sự dùng khi in: tra lại trong danh sách mới nhất từ server (không dùng IP cũ lưu trên trình duyệt)
    function current(c) {
      c = c || config;
      const manualDpi = c.dpi === 600 ? 600 : 300;
      if (c.mode === 'usb') return c.usbName ? { name: c.usbName, detail: 'USB trên máy này', dpi: manualDpi } : null;
      // HTTP trực tiếp: cổng web của máy in (80), không dùng Port TCP
      const addr = function (ip, port) { return c.mode === 'http' ? ip : ip + ':' + port; };
      if (c.source === 'manual') return c.ip ? { name: 'Máy in nhập tay', ip: c.ip, port: c.port, detail: addr(c.ip, c.port), dpi: manualDpi } : null;
      const p = printers.find(function (x) { return x.id === c.printerId; });
      return p ? { id: p.id, name: p.name, code: p.code, ip: p.ip, port: p.port, detail: (p.code ? p.code + ' · ' : '') + addr(p.ip, p.port), dpi: p.dpi || 300 } : null;
    }

    function summaryHtml(c) {
      c = c || config;
      const p = current(c);
      return p
        ? '<div class="fw-medium text-heading text-truncate">' + esc(p.name) + '</div>' +
          '<div class="small text-muted">' + esc(p.detail) + ' · ' + p.dpi + ' dpi <span class="badge bg-label-secondary ms-1">' + MODE_LABEL[c.mode] + '</span></div>'
        : '<div class="fw-medium text-heading">Chưa chọn máy in</div><div class="small text-muted">Bấm Đổi cấu hình để chọn</div>';
    }

    function open() { show(config, null); }

    function pick(c, onPick) { show(c || config, { onPick: onPick, config: c || config }); }

    function show(c, pickOptions) {
      picking = pickOptions;
      el.title.textContent = picking ? 'Chọn máy in cho lần in này' : TITLE;
      el.configSave.innerHTML = picking ? '<i class="icon-base ti tabler-check me-1"></i>Dùng máy in này' : SAVE_HTML;
      draftMode = c.mode;
      (c.source === 'manual' ? el.srcManual : el.srcList).checked = true;
      if (c.printerId) el.printer.value = c.printerId;
      renderPrinterPick();
      el.ip.value = c.ip || '';
      el.port.value = c.port || 9100;
      if (c.usbName && !Array.from(el.usb.options).some(function (o) { return o.value === c.usbName; })) {
        el.usb.add(new Option(c.usbName, c.usbName));
      }
      el.usb.value = c.usbName || '';
      el.dpi.value = String(c.dpi === 600 ? 600 : 300);
      el.testResult.textContent = '';
      renderModeUi();
      modal.show();
    }

    // Dropdown máy in: nút hiện máy đang chọn (giống dòng trong danh sách), dòng đang chọn đánh dấu active
    function renderPrinterPick() {
      const item = el.printerMenu.querySelector('[data-printer-id="' + el.printer.value + '"]');
      el.printerBtn.innerHTML = item ? item.innerHTML : '<span class="text-muted">Chưa có máy in, thêm ở Dữ liệu → Máy in</span>';
      el.printerMenu.querySelectorAll('[data-printer-id]').forEach(function (b) { b.classList.toggle('active', b === item); });
    }

    function renderModeUi() {
      const mode = draftMode;
      el.modes.forEach(function (b) {
        const on = b.dataset.mode === mode;
        b.className = 'btn ' + (on ? 'btn-primary' : 'btn-label-secondary');
        b.setAttribute('aria-checked', String(on));
      });
      const manual = el.srcManual.checked;
      el.agent.classList.toggle('d-none', mode === 'server' || mode === 'http');
      el.tcpBlock.classList.toggle('d-none', mode === 'usb');
      el.usbBlock.classList.toggle('d-none', mode !== 'usb');
      el.srcListBlock.classList.toggle('d-none', manual);
      el.srcManualBlock.classList.toggle('d-none', !manual);
      el.portBlock.classList.toggle('d-none', mode === 'http');
      el.dpiBlock.classList.toggle('d-none', !(mode === 'usb' || manual));
      el.testResult.textContent = '';
      if (mode === 'node' || mode === 'usb') checkAgent();
      if (mode === 'usb' && el.usb.options.length <= 1) loadUsbPrinters();
    }

    async function agent(path, options) {
      let res;
      try {
        res = await fetch(agentUrl + path, Object.assign({ signal: AbortSignal.timeout(AGENT_TIMEOUT_MS) }, options));
      } catch (err) {
        throw new Error('Agent ' + agentUrl + ' đang offline. Chế độ TCP/USB qua Node cần chạy agent trên máy này, hoặc chuyển sang Server TCP.');
      }
      const data = await res.json().catch(function () { return {}; });
      if (!res.ok || data.success === false) throw new Error(data.error || 'Agent trả về lỗi (' + res.status + ').');
      return data;
    }

    // Mở trang web của máy in (không in): no-cors chỉ biết tới được máy in hay không
    async function reach(ip) {
      if (!ip) throw new Error('Chưa có IP máy in.');
      try {
        await fetch('http://' + ip + '/', { method: 'GET', mode: 'no-cors', cache: 'no-store', signal: AbortSignal.timeout(HTTP_TIMEOUT_MS) });
      } catch (err) {
        throw new Error(err && err.name === 'TimeoutError'
          ? 'Máy in ' + ip + ' không trả lời sau ' + HTTP_TIMEOUT_MS / 1000 + ' giây.'
          : 'Không kết nối được http://' + ip + ' (máy in tắt / sai IP / khác mạng' +
            (location.protocol === 'https:' ? ', hoặc trình duyệt chặn vì trang https: cho phép "Nội dung không an toàn" cho trang này' : '') + ').');
      }
    }

    // POST ZPL thẳng tới web server của máy in. no-cors: không đọc được trả lời (chỉ biết đã tới máy in), body chữ = không cần preflight
    async function http(ip, zpl) {
      if (!ip) throw new Error('Chưa có IP máy in.');
      const url = 'http://' + ip + '/pstprnt';
      try {
        await fetch(url, { method: 'POST', mode: 'no-cors', body: zpl, signal: AbortSignal.timeout(HTTP_TIMEOUT_MS) });
      } catch (err) {
        if (err && err.name === 'TimeoutError') {
          const e = new Error('Máy in ' + ip + ' không trả lời sau ' + HTTP_TIMEOUT_MS / 1000 + ' giây, không rõ đã in chưa: kiểm tra máy in.');
          e.uncertain = true;
          throw e;
        }
        const e = new Error('Không gửi được tới máy in ' + url + ' (máy in tắt / sai IP / khác mạng' +
          (location.protocol === 'https:' ? ', hoặc trình duyệt chặn vì trang https: cho phép "Nội dung không an toàn" cho trang này' : '') + ').');
        e.unreachable = true;
        throw e;
      }
      return { success: true, unconfirmed: true };
    }

    // Việc in theo máy in đang chọn (trình duyệt gửi); Server TCP = null (server in)
    function job(zpl) {
      const c = config, p = current();
      if (!p) return null;
      if (c.mode === 'usb') return { path: '/print-usb', zpl: zpl, printerName: c.usbName };
      if (c.mode === 'http') return p.ip ? { path: '/pstprnt', zpl: zpl, printerIp: p.ip } : null;
      if (c.mode === 'node') return p.ip ? { path: '/print', zpl: zpl, printerIp: p.ip, printerPort: p.port } : null;
      return null;
    }

    // Gửi việc in (server đã điền biến): /pstprnt thẳng tới máy in, agent /print-usb { zpl, printerName } hoặc /print { zpl, printerIp, printerPort }
    async function send(job) {
      if (job.path === '/pstprnt') {
        try {
          return await http(job.printerIp, job.zpl);
        } catch (err) {
          if (!err.unreachable || !job.fallback) throw err;
          try {
            return await send(job.fallback);
          } catch (err2) {
            throw new Error(err.message + ' Thử qua agent: ' + err2.message);
          }
        }
      }
      const body = job.path === '/print-usb'
        ? { zpl: job.zpl, printerName: job.printerName }
        : { zpl: job.zpl, printerIp: job.printerIp, printerPort: job.printerPort };
      return agent(job.path, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) });
    }

    async function checkAgent() {
      el.agentUrl.textContent = agentUrl.replace(/^https?:\/\//, '');
      el.agentStatus.className = 'badge bg-label-secondary';
      el.agentStatus.textContent = 'Đang kiểm tra...';
      try {
        await agent('/health', { method: 'GET' });
        el.agentStatus.className = 'badge bg-label-success';
        el.agentStatus.textContent = 'Online';
      } catch (err) {
        el.agentStatus.className = 'badge bg-label-danger';
        el.agentStatus.textContent = 'Offline';
      }
    }

    async function loadUsbPrinters() {
      el.usbStatus.textContent = 'Đang tìm máy in...';
      try {
        const data = await agent('/usb-printers', { method: 'GET' });
        const list = data.printers || [];
        const cur = el.usb.value || config.usbName;
        el.usb.innerHTML = '<option value="">-- Chọn máy in USB --</option>' +
          list.map(function (n) { return '<option value="' + esc(n) + '">' + esc(n) + '</option>'; }).join('');
        if (cur && list.indexOf(cur) >= 0) el.usb.value = cur;
        el.usbStatus.textContent = list.length ? 'Tìm thấy ' + list.length + ' máy in' : 'Không tìm thấy máy in nào trên máy này';
      } catch (err) {
        el.usbStatus.textContent = err.message;
      }
    }

    // Kiểm tra kết nối theo phương thức đang chọn trong modal (không in tem):
    //   Server TCP: server mở / đóng kết nối tới IP:port · HTTP trực tiếp: trình duyệt mở trang web của máy in http://IP/
    //   TCP qua Node: agent online + agent gửi ~HS (Zebra trả trạng thái, không in) tới IP:port · USB qua Node: agent online + máy USB có trong danh sách
    async function testConnection() {
      const mode = draftMode;
      const target = mode === 'usb' ? { body: { usbName: el.usb.value } } : readDraftTarget();
      if (target.error) { showTest(false, target.error); return; }
      if (mode === 'usb' && !target.body.usbName) { showTest(false, 'Chưa chọn máy in USB.'); return; }
      el.testResult.className = 'small text-muted';
      el.testResult.textContent = 'Đang kiểm tra...';
      const started = performance.now();
      const ms = function () { return Math.round(performance.now() - started) + ' ms'; };
      try {
        if (mode === 'server') {
          const res = await opts.testConnection(target.body);
          if (!res.success) throw new Error(res.error);
          showTest(true, 'Kết nối được · ' + res.elapsedMs + ' ms');
          return;
        }
        if (mode === 'usb') {
          const data = await agent('/usb-printers', { method: 'GET' });
          if ((data.printers || []).indexOf(target.body.usbName) < 0)
            throw new Error('Agent online nhưng không thấy máy in "' + target.body.usbName + '" trên máy này (bấm Làm mới để tìm lại).');
          showTest(true, 'Agent online, có máy in ' + target.body.usbName + ' · ' + ms());
          return;
        }
        const ip = target.body.ip || (printers.find(function (x) { return x.id === target.body.printerId; }) || {}).ip;
        if (mode === 'http') {
          await reach(ip);
          showTest(true, 'Kết nối được http://' + ip + ' · ' + ms());
          return;
        }
        const port = target.body.port || (printers.find(function (x) { return x.id === target.body.printerId; }) || {}).port;
        await agent('/health', { method: 'GET' });
        await agent('/print', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ zpl: '~HS', printerIp: ip, printerPort: port }) });
        showTest(true, 'Agent online, kết nối được ' + ip + ':' + port + ' · ' + ms());
      } catch (err) {
        showTest(false, err.message);
      }
    }

    function showTest(ok, message) {
      el.testResult.className = 'small ' + (ok ? 'text-success' : 'text-danger');
      el.testResult.innerHTML = '<i class="icon-base ti ' + (ok ? 'tabler-circle-check' : 'tabler-circle-x') + ' me-1"></i>' + esc(message);
    }

    // Đọc máy in TCP đang chọn trong modal: { body: { printerId } | { ip, port } } hoặc { error }
    function readDraftTarget() {
      if (el.srcManual.checked) {
        const ip = el.ip.value.trim(), port = parseInt(el.port.value, 10);
        if (!IPV4.test(ip)) return { error: 'Địa chỉ IP không hợp lệ.' };
        if (!(port >= 1 && port <= 65535)) return { error: 'Port phải từ 1 đến 65535.' };
        return { body: { ip: ip, port: port } };
      }
      if (!el.printer.value) return { error: 'Chưa có máy in trong danh sách.' };
      return { body: { printerId: el.printer.value } };
    }

    function saveDraft() {
      const mode = draftMode;
      const base = picking ? Object.assign({}, config, picking.config) : config;
      const next = Object.assign({}, base, { mode: mode });
      // DPI chỉ dùng cho máy nhập tay / USB (máy trong danh sách theo màn Máy in)
      next.dpi = parseInt(el.dpi.value, 10) === 600 ? 600 : 300;
      if (mode === 'usb') {
        if (!el.usb.value) { notifyError('Vui lòng chọn máy in USB'); return; }
        next.usbName = el.usb.value;
      } else {
        const target = readDraftTarget();
        if (target.error) { notifyError(target.error); return; }
        next.source = el.srcManual.checked ? 'manual' : 'list';
        if (next.source === 'manual') { next.ip = target.body.ip; next.port = target.body.port; }
        else next.printerId = target.body.printerId;
      }
      if (picking) {
        const onPick = picking.onPick;
        modal.hide();
        onPick(next);
        return;
      }
      config = next;
      saveConfig();
      modal.hide();
      if (opts.onSave) opts.onSave(config);
    }

    el.modes.forEach(function (b) {
      b.addEventListener('click', function () { draftMode = b.dataset.mode; renderModeUi(); });
    });
    [el.srcList, el.srcManual].forEach(function (r) { r.addEventListener('change', renderModeUi); });
    el.printerMenu.addEventListener('click', function (e) {
      const b = e.target.closest('[data-printer-id]');
      if (!b) return;
      el.printer.value = b.dataset.printerId;
      renderPrinterPick();
      el.printer.dispatchEvent(new Event('change'));
    });
    renderPrinterPick();
    el.usbRefresh.addEventListener('click', loadUsbPrinters);
    el.test.addEventListener('click', testConnection);
    el.configSave.addEventListener('click', saveDraft);

    return {
      config: function () { return config; },
      current: current,
      modeLabel: function () { return MODE_LABEL[config.mode]; },
      summaryHtml: summaryHtml,
      open: open,
      pick: pick,
      agent: agent,
      send: send,
      job: job,
      modalElement: el.modal
    };
  }

  window.ToastPrinterConfig = { create: create, MODE_LABEL: MODE_LABEL };
})();
