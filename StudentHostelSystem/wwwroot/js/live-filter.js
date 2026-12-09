// Live filter bar, shared by Blocks, Units and Rooms (PIC: Lai Zheng Xiang)
//
// <form data-live-filter="#results"> ... </form>
//   - changing a dropdown reloads only #results by AJAX (no page reload)
//   - a dropdown outside the form joins it with form="formId" (HTML feature)
//   - typing in a search box waits until you stop typing (0.4 s), then reloads
//   - the address bar is updated too, so Refresh, Back and copied links keep the filters
// Paging links inside #results load by AJAX as well.

(function () {
    // Bootstrap tooltips (used on disabled Delete buttons) must be switched on after each reload
    function initTooltips(root) {
        root.querySelectorAll('[data-bs-toggle="tooltip"]').forEach(el => bootstrap.Tooltip.getOrCreateInstance(el));
    }

    // Build the URL from the form, leaving out empty boxes so the address stays short
    function urlOf(form) {
        const params = new URLSearchParams(new FormData(form));
        for (const [key, value] of [...params]) {
            if (value === '') params.delete(key);
        }
        const query = params.toString();
        return form.action + (query ? '?' + query : '');
    }

    function load(target, url) {
        // Hide any open tooltip first, or it stays on screen after its button is replaced
        document.querySelectorAll('.tooltip').forEach(t => t.remove());
        $(target).load(url, () => initTooltips(target));
        history.replaceState(null, '', url);
    }

    function submit(form) {
        load(document.querySelector(form.dataset.liveFilter), urlOf(form));
    }

    // Dropdowns inside the form, plus ones placed elsewhere with form="..." (e.g. rows per page in the footer)
    $(document).on('change', 'form[data-live-filter] select, select[form]', function () {
        if (this.form && this.form.dataset.liveFilter) submit(this.form);
    });

    let timer;
    $(document).on('input', 'form[data-live-filter] input[type=search]', function () {
        clearTimeout(timer);
        timer = setTimeout(() => submit(this.form), 400);
    });

    // Pressing Enter in the search box
    $(document).on('submit', 'form[data-live-filter]', function (e) {
        e.preventDefault();
        clearTimeout(timer);
        submit(this);
    });

    // Paging links inside the results
    $(document).on('click', '[data-live-results] .pagination a', function (e) {
        e.preventDefault();
        load(this.closest('[data-live-results]'), this.href);
    });

    initTooltips(document);
})();
