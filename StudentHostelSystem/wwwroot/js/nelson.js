// Debounced AJAX search-as-you-type (Practical 03)
let searchTimer = null;
$(document).on('input', '.search-live', function () {
    const form = this.form;
    clearTimeout(searchTimer);
    searchTimer = setTimeout(() => {
        if (form) $(form).trigger('submit');
    }, 450);
});

// Auto-submit select / date / month filters
$(document).on('change', '.auto-submit', function () {
    if (this.form) $(this.form).trigger('submit');
});

// Highlight active AJAX status tab
$(document).on('click', '.filter-tab', function () {
    const group = $(this).closest('.btn-group');
    group.find('.filter-tab').removeClass('btn-primary').addClass('btn-outline-primary');
    $(this).removeClass('btn-outline-primary').addClass('btn-primary');
});

// Multiple visitors dynamic rows
function initVisitorRows(maxPerDay) {
    const container = document.getElementById('visitorRows');
    const addBtn = document.getElementById('addVisitorBtn');
    if (!container || !addBtn) return;

    function updateButtons() {
        const rows = container.querySelectorAll('.visitor-row');
        rows.forEach(row => {
            const btn = row.querySelector('.remove-visitor-btn');
            if (btn) btn.disabled = rows.length <= 1;
        });
        addBtn.disabled = rows.length >= maxPerDay;
    }

    addBtn.addEventListener('click', () => {
        const rows = container.querySelectorAll('.visitor-row');
        if (rows.length >= maxPerDay) return;

        const row = document.createElement('div');
        row.className = 'input-group visitor-row';
        row.innerHTML = `
            <span class="input-group-text">Visitor</span>
            <input type="text" name="VisitorNames" class="form-control" placeholder="Full Name as per IC / Passport" required maxlength="100" />
            <button type="button" class="btn btn-outline-danger remove-visitor-btn" title="Remove">
                <i class="bi bi-trash"></i>
            </button>`;
        container.appendChild(row);
        updateButtons();
    });

    container.addEventListener('click', e => {
        const btn = e.target.closest('.remove-visitor-btn');
        if (!btn) return;
        const rows = container.querySelectorAll('.visitor-row');
        if (rows.length > 1) {
            btn.closest('.visitor-row').remove();
            updateButtons();
        }
    });

    updateButtons();
}
