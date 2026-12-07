// VI | EN switch (ADR-006). Progressive enhancement over the POST form in _LanguageSwitch: set the culture cookie in the
// background, then reload with location.replace so the switch replaces the current history entry instead of adding
// one (Back goes straight to the previous page). Without JS the plain form post + redirect still works.
(function () {
  document.querySelectorAll('form.hub-lang').forEach(function (form) {
    if (form.dataset.hubLang) return; // the partial (and this script) may appear more than once per page
    form.dataset.hubLang = '1';
    form.addEventListener('submit', function (e) {
      var btn = e.submitter;
      if (!btn || !window.fetch) return;
      e.preventDefault();
      if (btn.getAttribute('aria-pressed') === 'true') return; // already in that language
      var data = new FormData(form);
      data.set('culture', btn.value);
      form.querySelectorAll('button').forEach(function (b) { b.disabled = true; });
      fetch(form.action, { method: 'POST', body: data, credentials: 'same-origin', redirect: 'manual' })
        .then(function (res) {
          if (res.type !== 'opaqueredirect' && !res.ok) throw new Error(res.status);
          location.replace(location.href);
        })
        .catch(function () { // fall back to the normal post (form.submit() does not send the clicked button)
          var input = document.createElement('input');
          input.type = 'hidden'; input.name = 'culture'; input.value = btn.value;
          form.appendChild(input);
          form.submit();
        });
    });
  });
})();
