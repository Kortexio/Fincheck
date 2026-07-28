(function () {
    function bindLoginLoading() {
        var form = document.getElementById('fc-login-form');
        var overlay = document.getElementById('fc-login-loading');
        var submit = document.getElementById('fc-login-submit');
        if (!form || !overlay || form.dataset.fcLoadingBound === '1') return;

        form.dataset.fcLoadingBound = '1';
        form.addEventListener('submit', function () {
            if (typeof form.checkValidity === 'function' && !form.checkValidity()) return;

            overlay.hidden = false;
            overlay.classList.add('is-active');
            overlay.setAttribute('aria-busy', 'true');

            if (submit) {
                submit.disabled = true;
                submit.textContent = 'A entrar...';
            }

            form.querySelectorAll('input, button').forEach(function (el) {
                if (el === submit) return;
                el.readOnly = true;
            });
            form.querySelectorAll('a').forEach(function (el) {
                el.style.pointerEvents = 'none';
                el.setAttribute('aria-disabled', 'true');
            });
        });
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', bindLoginLoading);
    } else {
        bindLoginLoading();
    }
})();
