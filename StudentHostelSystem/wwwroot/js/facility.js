// Facility Maintenance & Booking shared scripts (PIC: Desmond Ong Li Heng)
(function () {
    // =========================================================================
    // 1. AJAX sorting inside [data-live-results] (pairs with live-filter.js)
    // =========================================================================
    $(document).on('click', '[data-live-results] a[data-live-sort]', function (e) {
        e.preventDefault();
        const link = this;
        const container = link.closest('[data-live-results]');
        const url = new URL(link.href, window.location.origin);

        // Keep hidden sort & dir inputs inside #filterForm synced so subsequent search/pageSize keeps sort
        const form = document.querySelector('form[data-live-filter]');
        if (form) {
            const sortInput = form.querySelector('input[name="sort"]');
            const dirInput = form.querySelector('input[name="dir"]');
            if (sortInput) sortInput.value = url.searchParams.get('sort') || '';
            if (dirInput) dirInput.value = url.searchParams.get('dir') || '';
        }

        document.querySelectorAll('.tooltip').forEach(t => t.remove());
        $(container).load(link.href, () => {
            container.querySelectorAll('[data-bs-toggle="tooltip"]').forEach(el => bootstrap.Tooltip.getOrCreateInstance(el));
        });
        history.replaceState(null, '', link.href);
    });

    // =========================================================================
    // 2. Drag-and-Drop Multiple Photo Upload
    // =========================================================================
    document.querySelectorAll('[data-dropzone]').forEach(zone => {
        const input = zone.querySelector('input[type="file"]');
        const preview = document.querySelector(zone.dataset.preview);
        if (!input || !preview) return;

        let stagedFiles = [];

        function syncInputFiles() {
            const dt = new DataTransfer();
            stagedFiles.forEach(f => dt.items.add(f));
            input.files = dt.files;
        }

        function renderPreviews() {
            preview.innerHTML = '';
            stagedFiles.forEach((file, idx) => {
                const tile = document.createElement('div');
                tile.className = 'fac-photo-tile';

                const img = document.createElement('img');
                img.alt = file.name;
                const url = URL.createObjectURL(file);
                img.onload = () => URL.revokeObjectURL(url);
                img.src = url;

                const btn = document.createElement('button');
                btn.type = 'button';
                btn.className = 'btn btn-danger btn-remove-photo';
                btn.title = 'Remove';
                btn.innerHTML = '<i class="bi bi-x-lg"></i>';
                btn.addEventListener('click', ev => {
                    ev.stopPropagation();
                    stagedFiles.splice(idx, 1);
                    syncInputFiles();
                    renderPreviews();
                });

                tile.appendChild(img);
                tile.appendChild(btn);
                preview.appendChild(tile);
            });
        }

        function addFiles(fileList) {
            Array.from(fileList).forEach(file => {
                if (!/^image\/(jpeg|png)$/i.test(file.type)) return;
                // Avoid exact duplicates by name+size
                if (!stagedFiles.some(f => f.name === file.name && f.size === file.size)) {
                    stagedFiles.push(file);
                }
            });
            syncInputFiles();
            renderPreviews();
        }

        zone.addEventListener('click', e => {
            if (e.target !== input) input.click();
        });

        input.addEventListener('change', () => {
            if (input.files && input.files.length > 0) {
                addFiles(input.files);
            }
        });

        ['dragenter', 'dragover'].forEach(evt => {
            zone.addEventListener(evt, e => {
                e.preventDefault();
                zone.classList.add('dragover');
            });
        });

        ['dragleave', 'drop'].forEach(evt => {
            zone.addEventListener(evt, e => {
                e.preventDefault();
                zone.classList.remove('dragover');
            });
        });

        zone.addEventListener('drop', e => {
            if (e.dataTransfer && e.dataTransfer.files) {
                addFiles(e.dataTransfer.files);
            }
        });
    });

    // =========================================================================
    // 3. AJAX delete existing photo on Facility/Edit
    // =========================================================================
    $(document).on('click', '[data-delete-photo]', function () {
        const btn = $(this);
        if (!confirm('Remove this photo?')) return;
        const url = btn.data('delete-photo');
        const token = $('input[name="__RequestVerificationToken"]').first().val();

        $.post(url, { __RequestVerificationToken: token })
            .done(() => {
                btn.closest('.fac-photo-tile').fadeOut(180, function () { $(this).remove(); });
            })
            .fail(() => alert('Could not remove photo. Please try again.'));
    });
})();
