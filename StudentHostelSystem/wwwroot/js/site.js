// Shared jQuery code for every page.

// Mobile: open / close the sidebar (menu button + dark backdrop)
$(document).on('click', '[data-sidebar-toggle]', e => {
    e.preventDefault();
    $('body').toggleClass('sidebar-open');
});

// Keep a sidebar group open if one of its sub-links is the current page
$('.sidebar-sub a.active').closest('.collapse').addClass('show')
    .prev('.sidebar-link').attr('aria-expanded', 'true');

// Trim input on change
$(document).on('change', '[data-trim]', e => {
    e.target.value = e.target.value.trim();
});

// Auto uppercase while preserving cursor position
$(document).on('input', '[data-upper]', e => {
    const a = e.target.selectionStart;
    const b = e.target.selectionEnd;
    e.target.value = e.target.value.toUpperCase();
    e.target.setSelectionRange(a, b);
});

// Live photo preview for .upload-box
$(document).on('change', '.upload-box input[type=file]', e => {
    const input = e.target;
    const f = input.files && input.files[0];
    const box = $(input).closest('.upload-box');
    const img = box.find('img');
    const placeholder = box.find('.upload-placeholder');

    if (img.data('origSrc') === undefined) {
        img.data('origSrc', img.attr('src') || '');
    }

    if (f && f.type.startsWith('image/')) {
        const url = URL.createObjectURL(f);
        img.off('load').on('load', () => URL.revokeObjectURL(url));
        img.attr('src', url).removeClass('d-none');
        placeholder.addClass('d-none');
    } else {
        const orig = img.data('origSrc');
        if (orig) {
            img.attr('src', orig).removeClass('d-none');
            placeholder.addClass('d-none');
        } else {
            img.attr('src', '').addClass('d-none');
            placeholder.removeClass('d-none');
        }
        if (f) input.value = '';
    }
});

// AJAX filter form & sorting/paging links (data-ajax-filter / data-ajax-link)
$(document).on('submit', 'form[data-ajax-filter]', function (e) {
    e.preventDefault();
    const target = $(this).data('ajax-filter');
    const url = this.action + '?' + $(this).serialize();
    $(target).load(url);
});

$(document).on('click', 'a[data-ajax-link], #studentTable .pagination a, #adminTable .pagination a', function (e) {
    const href = $(this).attr('href');
    if (!href || href === '#') return;
    e.preventDefault();
    const target = $(this).data('ajax-link') || '#' + $(this).closest('#studentTable, #adminTable').attr('id');
    $(target).load(href);
});

// Country flag phone selector + per-country format validation
function syncPhoneInputUI($group) {
    const $btn = $group.find('.country-select-btn');
    const example = $btn.attr('data-phone-example') || '';
    const $input = $group.find('input[name="PhoneNumber"]');
    if (example && $input.length) {
        $input.attr('placeholder', example);
    }
    const $hint = $group.closest('div.mb-3, div.mb-4').find('[data-phone-hint]');
    if ($hint.length && example) {
        $hint.text(`Format for ${$btn.attr('data-phone-country-name')}: ${example}`);
    }
}

if ($.validator && $.validator.unobtrusive) {
    $.validator.addMethod('countryphone', function (value, element) {
        if (this.optional(element)) return true;
        const raw = (value || '').trim();
        if (!/^[0-9\-\s]+$/.test(raw)) return false;

        const $btn = $(element).closest('.input-group').find('.country-select-btn');
        const pattern = $btn.attr('data-phone-pattern');
        if (!pattern) return true;

        const digits = raw.replace(/[\s\-]/g, '');
        return new RegExp(pattern).test(digits);
    }, function (_params, element) {
        const $btn = $(element).closest('.input-group').find('.country-select-btn');
        const name = $btn.attr('data-phone-country-name') || 'selected country';
        const example = $btn.attr('data-phone-example') || '';
        return `Invalid ${name} phone format (${example}).`;
    });

    $.validator.unobtrusive.adapters.addBool('countryphone');
}

$(function () {
    $('.country-select-btn').each(function () {
        syncPhoneInputUI($(this).closest('.input-group'));
    });
});

$(document).on('click', '[data-country-code]', function () {
    const btn = $(this);
    const group = btn.closest('.input-group');
    group.find('input[name="PhoneCountry"]').val(btn.data('country-code'));
    group.find('.country-flag-current').html(btn.find('svg.country-flag').prop('outerHTML'));
    group.find('.country-label-current').text(btn.data('country-label'));
    group.find('.country-select-btn')
        .attr('data-phone-pattern', btn.attr('data-phone-pattern'))
        .attr('data-phone-example', btn.attr('data-phone-example'))
        .attr('data-phone-country-name', btn.data('country-label'));
    group.find('[data-country-code]').removeClass('active');
    btn.addClass('active');

    syncPhoneInputUI(group);

    const $phoneInput = group.find('input[name="PhoneNumber"]');
    if ($phoneInput.length && ($phoneInput.val() || '').trim() !== '' && $.fn.valid && $phoneInput.closest('form').data('validator')) {
        $phoneInput.valid();
    }
});

// Live password difficulty checklist & instant validation
function updatePasswordChecklist($input) {
    const val = $input.val() || '';
    const $list = $input.closest('.mb-3, .mb-4').find('[data-pw-checklist]');
    if (!$list.length) return;

    const checks = {
        len: val.length >= 8,
        upper: /[A-Z]/.test(val),
        symbol: /[^A-Za-z0-9\s]/.test(val)
    };

    Object.entries(checks).forEach(([rule, ok]) => {
        const $item = $list.find(`[data-pw-rule="${rule}"]`);
        const $icon = $item.find('i');
        $item.removeClass('text-muted text-success text-danger');
        $icon.removeClass('bi-circle bi-check-circle-fill bi-x-circle-fill');

        if (val.length === 0) {
            $item.addClass('text-muted');
            $icon.addClass('bi-circle');
        } else if (ok) {
            $item.addClass('text-success');
            $icon.addClass('bi-check-circle-fill');
        } else {
            $item.addClass('text-danger');
            $icon.addClass('bi-x-circle-fill');
        }
    });
}

function updateConfirmMatch($confirm) {
    const targetSelector = $confirm.data('password-confirm');
    const $pw = $(targetSelector);
    const $fb = $confirm.closest('.mb-3, .mb-4').find('[data-match-feedback]');
    if (!$pw.length || !$fb.length) return;

    const cVal = $confirm.val() || '';
    const pVal = $pw.val() || '';
    $fb.removeClass('d-none text-success text-danger');

    if (cVal.length === 0) {
        $fb.addClass('d-none').text('');
    } else if (cVal === pVal) {
        $fb.addClass('text-success').html('<i class="bi bi-check-circle-fill me-1"></i>Passwords match');
    } else {
        $fb.addClass('text-danger').html('<i class="bi bi-x-circle-fill me-1"></i>Passwords do not match');
    }
}

$(document).on('input', '[data-password-input]', function () {
    const $el = $(this);
    updatePasswordChecklist($el);
    if ($.fn.valid && $el.closest('form').data('validator')) {
        $el.valid();
    }
    const confirmSelector = $el.data('password-input');
    if (confirmSelector) {
        const $confirm = $(confirmSelector);
        if ($confirm.length && ($confirm.val() || '').length > 0) {
            updateConfirmMatch($confirm);
            if ($.fn.valid && $confirm.closest('form').data('validator')) {
                $confirm.valid();
            }
        }
    }
});

$(document).on('input', '[data-password-confirm]', function () {
    const $el = $(this);
    updateConfirmMatch($el);
    if ($.fn.valid && $el.closest('form').data('validator')) {
        $el.valid();
    }
});

// Live field validation while typing on forms marked data-live-validate
let liveRemoteTimer = null;
$(document).on('input change', 'form[data-live-validate] input:not([type=file]):not([data-password-input]):not([data-password-confirm]), form[data-live-validate] select', function () {
    const $el = $(this);
    if (!$.fn.valid || !$el.closest('form').data('validator')) return;

    if ($el.is('[data-val-remote]')) {
        clearTimeout(liveRemoteTimer);
        liveRemoteTimer = setTimeout(() => $el.valid(), 300);
    } else {
        $el.valid();
    }
});

// Show / hide password toggle button
$(document).on('click', '[data-toggle-password]', function () {
    const $btn = $(this);
    const $input = $btn.closest('.input-group').find('input');
    const $icon = $btn.find('i');
    const show = $input.attr('type') === 'password';
    $input.attr('type', show ? 'text' : 'password');
    $icon.toggleClass('bi-eye', !show).toggleClass('bi-eye-slash', show);
    $btn.attr('aria-label', show ? 'Hide password' : 'Show password');
});
