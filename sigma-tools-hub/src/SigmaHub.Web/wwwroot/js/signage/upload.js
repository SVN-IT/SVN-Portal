// Prepares and sends one library file (REQ-002 business rule 5), shared by the library and the playlist editor.
// The browser makes the thumbnail and reads the size / length first; a PDF is turned into one JPEG per page with pdf.js,
// sent together with the original in one request, because TVs cannot show PDFs (AC-3).
(function () {
  'use strict';

  var S = window.HubSignage;
  var THUMB_WIDTH = 480;
  var PDF_WIDTH = 1920;
  var MAX_PAGES = 300; // MediaStore.MaxPages
  var ACCEPT = 'image/jpeg,image/png,image/webp,image/gif,video/mp4,video/webm,application/pdf,.jpg,.jpeg,.png,.webp,.gif,.mp4,.webm,.pdf';

  if (window.pdfjsLib) pdfjsLib.GlobalWorkerOptions.workerSrc = HubApi.url('lib/pdfjs/pdf.worker.min.js');

  function ext(name) { var m = /\.([a-z0-9]+)$/i.exec(name); return m ? m[1].toLowerCase() : ''; }
  function baseName(name) { return name.replace(/\.[^.]+$/, ''); }

  function kindOf(name) {
    var e = ext(name);
    return /^(jpe?g|png|webp|gif)$/.test(e) ? 'image' : /^(mp4|webm)$/.test(e) ? 'video' : e === 'pdf' ? 'pdf' : null;
  }

  function canvasThumb(source, w, h) {
    var scale = Math.min(1, THUMB_WIDTH / w);
    var c = document.createElement('canvas');
    c.width = Math.max(1, Math.round(w * scale));
    c.height = Math.max(1, Math.round(h * scale));
    c.getContext('2d').drawImage(source, 0, 0, c.width, c.height);
    return new Promise(function (resolve) { c.toBlob(function (b) { resolve(b); }, 'image/jpeg', 0.8); });
  }

  function imageInfo(file) {
    return new Promise(function (resolve) {
      var url = URL.createObjectURL(file);
      var img = new Image();
      img.onload = function () {
        var w = img.naturalWidth, h = img.naturalHeight;
        canvasThumb(img, w, h).then(function (thumb) {
          URL.revokeObjectURL(url);
          resolve({ width: w, height: h, thumb: thumb });
        }, function () { URL.revokeObjectURL(url); resolve({ width: w, height: h }); });
      };
      img.onerror = function () { URL.revokeObjectURL(url); resolve({}); };
      img.src = url;
    });
  }

  // Length, size and a frame at ~1 s. If this browser cannot decode the video, TVs most likely cannot either: warn.
  function videoInfo(file) {
    return new Promise(function (resolve) {
      var url = URL.createObjectURL(file);
      var v = document.createElement('video');
      var done = false;
      var info = { playable: false };
      function finish() { if (done) return; done = true; URL.revokeObjectURL(url); resolve(info); }
      var timer = setTimeout(finish, 10000);
      v.muted = true;
      v.preload = 'auto';
      v.onloadedmetadata = function () {
        info.duration = isFinite(v.duration) ? v.duration : null;
        info.width = v.videoWidth || null;
        info.height = v.videoHeight || null;
        info.playable = !!v.videoWidth;
        v.currentTime = Math.min(1, (v.duration || 2) / 2);
      };
      v.onseeked = function () {
        if (!v.videoWidth) { clearTimeout(timer); finish(); return; }
        canvasThumb(v, v.videoWidth, v.videoHeight).then(function (thumb) { info.thumb = thumb; clearTimeout(timer); finish(); },
          function () { clearTimeout(timer); finish(); });
      };
      v.onerror = function () { clearTimeout(timer); finish(); };
      v.src = url;
    });
  }

  function renderPage(pdf, n) {
    return pdf.getPage(n).then(function (page) {
      var base = page.getViewport({ scale: 1 });
      var scale = Math.min(4, PDF_WIDTH / base.width);
      var vp = page.getViewport({ scale: scale });
      var c = document.createElement('canvas');
      c.width = Math.round(vp.width);
      c.height = Math.round(vp.height);
      var ctx = c.getContext('2d');
      ctx.fillStyle = '#ffffff';
      ctx.fillRect(0, 0, c.width, c.height);
      return page.render({ canvasContext: ctx, viewport: vp }).promise.then(function () {
        return new Promise(function (resolve) { c.toBlob(function (b) { resolve(b); }, 'image/jpeg', 0.9); });
      }).then(function (blob) {
        var out = { blob: blob, width: c.width, height: c.height };
        if (n !== 1) return out;
        return canvasThumb(c, c.width, c.height).then(function (thumb) { out.thumb = thumb; return out; });
      });
    });
  }

  function pdfInfo(file, onStatus) {
    if (!window.pdfjsLib) return Promise.reject(new Error(hubT('Js.Media.PdfError')));
    var info = { pages: [] };
    return file.arrayBuffer().then(function (buf) {
      return pdfjsLib.getDocument({ data: buf }).promise;
    }).then(function (pdf) {
      if (pdf.numPages > MAX_PAGES) throw new Error(hubT('Js.Media.PdfTooLong', MAX_PAGES));
      var chain = Promise.resolve();
      for (var n = 1; n <= pdf.numPages; n++) {
        (function (n) {
          chain = chain.then(function () {
            onStatus(hubT('Js.Media.PdfPage', n, pdf.numPages), (n - 1) / pdf.numPages * 100);
            return renderPage(pdf, n).then(function (page) {
              info.pages.push(page.blob);
              if (n === 1) { info.thumb = page.thumb; info.width = page.width; info.height = page.height; }
            });
          });
        })(n);
      }
      return chain.then(function () { return info; });
    }, function () {
      throw new Error(hubT('Js.Media.PdfError'));
    });
  }

  // Checks the file and gathers what the server needs. onStatus(text, percent, tone) reports progress.
  function prepare(file, maxFile, onStatus) {
    var kind = kindOf(file.name);
    if (!kind) return Promise.reject(new Error(hubT('Js.Media.BadType')));
    if (maxFile && file.size > maxFile) return Promise.reject(new Error(hubT('Js.Media.TooBig', S.bytes(maxFile))));
    onStatus(hubT('Js.Media.Preparing'), 0);
    var info = kind === 'image' ? imageInfo(file) : kind === 'video' ? videoInfo(file) : pdfInfo(file, onStatus);
    return info.then(function (i) {
      if (kind === 'video' && !i.playable) onStatus(hubT('Js.Media.VideoWarn'), 0, 'warning');
      i.file = file;
      i.kind = kind;
      return i;
    });
  }

  // Posts a prepared file to url (admin/media/api for a new file, admin/media/api/{id}/replace for a new version).
  function send(url, info, maxFile, onProgress) {
    return new Promise(function (resolve, reject) {
      var fd = new FormData();
      fd.append('file', info.file, info.file.name);
      if (info.thumb) fd.append('thumb', info.thumb, 'thumb.jpg');
      (info.pages || []).forEach(function (blob, i) { fd.append('pages', blob, 'page' + (i + 1) + '.jpg'); });
      fd.append('name', baseName(info.file.name));
      if (info.width) fd.append('width', info.width);
      if (info.height) fd.append('height', info.height);
      if (info.duration) fd.append('duration', info.duration);
      var x = new XMLHttpRequest();
      x.open('POST', HubApi.url(url));
      x.setRequestHeader('RequestVerificationToken', HubApi.token());
      x.setRequestHeader('X-Requested-With', 'XMLHttpRequest');
      x.upload.onprogress = function (ev) {
        if (ev.lengthComputable) onProgress(ev.loaded / ev.total * 100);
      };
      x.onload = function () {
        if (x.status === 401) { window.location.href = HubApi.url('admin/account/login'); return; }
        // IIS refuses bodies over web.config's maxAllowedContentLength before the app runs (404.13), Kestrel says 413.
        if (x.status === 413 || x.status === 404) { reject(new Error(hubT('Js.Media.TooBig', S.bytes(Math.min(maxFile || Infinity, 2 * 1024 * 1024 * 1024))))); return; }
        var res;
        try { res = JSON.parse(x.responseText); } catch (e) { reject(new Error(hubT('Js.Api.ServerError', x.status))); return; }
        if (!res.success) { reject(new Error(res.error)); return; }
        resolve(res);
      };
      x.onerror = function () { reject(new Error(hubT('Js.Media.NetError'))); };
      x.send(fd);
    });
  }

  // Opens the file chooser for one file (used by "Replace file").
  function chooseOne(onFile) {
    var input = document.createElement('input');
    input.type = 'file';
    input.accept = ACCEPT;
    input.className = 'd-none';
    // In the page, as some browsers ignore click() on a detached input.
    document.body.appendChild(input);
    input.addEventListener('change', function () {
      var f = input.files && input.files[0];
      input.remove();
      if (f) onFile(f);
    });
    input.addEventListener('cancel', function () { input.remove(); });
    input.click();
  }

  // Shared labels for a library row: kind badge, icon and "N trang" / video length.
  function kindLabel(r) {
    return r.kind === 'video' ? hubT('Js.Media.Video') : r.kind === 'pdf' ? hubT('Js.Media.Pdf') : hubT('Js.Media.Image');
  }
  function kindTone(r) { return r.kind === 'video' ? 'bg-label-info' : r.kind === 'pdf' ? 'bg-label-warning' : 'bg-label-success'; }
  function kindIcon(r) { return r.kind === 'video' ? 'tabler-movie' : r.kind === 'pdf' ? 'tabler-file-type-pdf' : 'tabler-photo'; }
  function lengthLabel(r) {
    if (r.kind === 'pdf') return hubT('Js.Media.Pages', r.pages);
    if (r.kind === 'video' && r.durationSec) return S.duration(r.durationSec);
    return '';
  }

  window.HubUpload = {
    prepare: prepare, send: send, chooseOne: chooseOne, kindOf: kindOf,
    kindLabel: kindLabel, kindTone: kindTone, kindIcon: kindIcon, lengthLabel: lengthLabel
  };
})();
