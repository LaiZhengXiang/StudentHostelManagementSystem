// Shared jQuery code for every page.

// Mobile: open / close the sidebar (menu button + dark backdrop)
$(document).on('click', '[data-sidebar-toggle]', e => {
    e.preventDefault();
    $('body').toggleClass('sidebar-open');
});

// Keep a sidebar group open if one of its sub-links is the current page
$('.sidebar-sub a.active').closest('.collapse').addClass('show')
    .prev('.sidebar-link').attr('aria-expanded', 'true');
