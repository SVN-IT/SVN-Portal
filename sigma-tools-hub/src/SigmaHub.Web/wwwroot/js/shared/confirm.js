// Shared confirmation dialog for admin screens (SweetAlert2 bundled with Vuexy), same setup as toast:
// Bootstrap buttons instead of SweetAlert's own styling, Cancel focused by default, plain-text title.
// Usage: HubConfirm.danger({ title: hubT('Js.Tools.DeleteTitle'), html: hubT('Js.Tools.DeleteBody', '<strong>' + esc(name) + '</strong>') })
//        .then(function (ok) { if (ok) ... });   html must already be escaped by the caller.
(function () {
  'use strict';

  function danger(options) {
    return Swal.fire({
      titleText: options.title,
      html: options.html,
      icon: 'warning',
      showCancelButton: true,
      confirmButtonText: options.confirmText || hubT('Js.Common.Delete'),
      cancelButtonText: options.cancelText || hubT('Js.Common.Cancel'),
      focusCancel: true,
      buttonsStyling: false,
      // Vuexy already spaces .swal2-actions buttons; no extra margin classes here.
      customClass: { confirmButton: 'btn btn-danger', cancelButton: 'btn btn-label-secondary' }
    }).then(function (result) { return result.isConfirmed === true; });
  }

  window.HubConfirm = { danger: danger };
})();
