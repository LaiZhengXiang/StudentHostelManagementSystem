// Hostel Layout tree: Block > Floor > Unit > Room (PIC: Lai Zheng Xiang)
//
// Each row is a .tree-node with a data-id ("A", "A-01", "A-01-01", "A-01-01-A").
// Its children are inside .tree-kids, which is hidden until the row is opened.
//   - Click a row's arrow/name to open or close it
//   - Open rows are remembered in localStorage, so coming back (e.g. after editing a room) shows the same rows open
//   - ?open=A-01-01 in the address opens the path to that row and highlights it
//   - The search box and gender filter hide rows that don't match and open the path to the ones that do

(function () {
    const tree = document.getElementById('hostelTree');
    if (!tree) return;

    const KEY = 'shms-tree-open';
    const search = document.getElementById('treeSearch');
    const gender = document.getElementById('treeGender');
    let saved = new Set(JSON.parse(localStorage.getItem(KEY) || '[]'));   // IDs of open rows

    const save = () => localStorage.setItem(KEY, JSON.stringify([...saved]));
    const allNodes = () => tree.querySelectorAll('.tree-node');
    const kidsOf = node => node.querySelectorAll(':scope > .tree-kids > .tree-node');
    const searching = () => search.value.trim() !== '';

    // Open or close one row (rooms have no children, so nothing happens for them)
    function setOpen(node, open) {
        const toggle = node.querySelector(':scope > .tree-row > .tree-toggle');
        const kids = node.querySelector(':scope > .tree-kids');
        if (!toggle || !kids) return;
        toggle.setAttribute('aria-expanded', open);
        kids.hidden = !open;
    }

    // Put every row back to how the admin left it
    function restore() {
        allNodes().forEach(n => setOpen(n, saved.has(n.dataset.id)));
    }

    // Click on a row's toggle button
    tree.addEventListener('click', e => {
        const toggle = e.target.closest('.tree-toggle');
        if (!toggle) return;
        const node = toggle.closest('.tree-node');
        const open = toggle.getAttribute('aria-expanded') !== 'true';
        setOpen(node, open);

        // While searching, opening is only temporary, so don't remember it
        if (!searching()) {
            open ? saved.add(node.dataset.id) : saved.delete(node.dataset.id);
            save();
        }
    });

    // Open all / Close all
    document.getElementById('treeOpenAll').addEventListener('click', () => {
        allNodes().forEach(n => { setOpen(n, true); if (n.querySelector('.tree-kids')) saved.add(n.dataset.id); });
        save();
    });
    document.getElementById('treeCloseAll').addEventListener('click', () => {
        allNodes().forEach(n => setOpen(n, false));
        saved.clear();
        save();
    });

    // Search: a row is shown if it matches, if something inside it matches, or if a parent matched.
    // Returns true when this row or something inside it matches.
    function filterNode(node, q, parentMatched) {
        const own = q !== '' && node.dataset.text.includes(q);
        let inside = false;
        kidsOf(node).forEach(kid => { if (filterNode(kid, q, parentMatched || own)) inside = true; });

        node.hidden = q !== '' && !(own || inside || parentMatched);
        if (q !== '') setOpen(node, inside);   // open the path down to the matches
        return own || inside;
    }

    function applyFilters() {
        const q = search.value.trim().toLowerCase();
        const g = gender.value;
        let shown = 0;

        tree.querySelectorAll(':scope > .tree-node').forEach(block => {
            const genderOk = g === '' || block.dataset.gender === g;
            const match = filterNode(block, q, false);
            block.hidden = !genderOk || (q !== '' && !match);
            if (!block.hidden) shown++;
        });

        if (q === '') restore();   // search cleared: back to the rows the admin had open
        tree.querySelector('.tree-nomatch').hidden = shown > 0 || tree.querySelectorAll(':scope > .tree-node').length === 0;
    }

    search.addEventListener('input', applyFilters);
    gender.addEventListener('change', applyFilters);

    // ?open=ID: open every row above it (and the row itself), then scroll to it and flash it
    function reveal(id) {
        const target = document.getElementById('node-' + id);
        if (!target) return;
        for (let n = target; n; n = n.parentElement.closest('.tree-node')) {
            if (n !== target || n.querySelector('.tree-kids')) {
                setOpen(n, true);
                saved.add(n.dataset.id);
            }
        }
        save();
        const row = target.querySelector(':scope > .tree-row');
        row.scrollIntoView({ block: 'center' });
        row.classList.add('tree-flash');
    }

    restore();
    const open = new URLSearchParams(location.search).get('open');
    if (open) reveal(open);

    // Tooltips on the disabled Delete buttons
    tree.querySelectorAll('[data-bs-toggle="tooltip"]').forEach(el => bootstrap.Tooltip.getOrCreateInstance(el));
})();
