// The catalog's "Sort" control: an on-theme ARIA select-only combobox (a button-like trigger plus
// a listbox popup). The server does the sorting, so an order covers every page of the catalog and
// not only the products on screen. The choice is kept in a cookie, which the catalog page reads, so
// it sticks across pages and visits. Choosing an order reloads the catalog from its first page.
(function () {
    const COOKIE = 'catalog-sort';
    const ONE_YEAR = 60 * 60 * 24 * 365;

    // -- custom combobox control --------------------------------------------------

    const root = () => document.querySelector('[data-catalog-sort]');
    const triggerOf = r => r.querySelector('[data-catalog-sort-trigger]');
    const listboxOf = r => r.querySelector('[data-catalog-sort-listbox]');
    const optionsOf = r => Array.from(r.querySelectorAll('[role="option"]'));
    const isOpen = r => triggerOf(r).getAttribute('aria-expanded') === 'true';

    function setActive(r, opt) {
        if (!opt) return;
        for (const o of optionsOf(r)) o.classList.toggle('is-active', o === opt);
        triggerOf(r).setAttribute('aria-activedescendant', opt.id);
        opt.scrollIntoView({ block: 'nearest' });
    }

    function activeOption(r) {
        return optionsOf(r).find(o => o.classList.contains('is-active')) || null;
    }

    function open(r) {
        listboxOf(r).hidden = false;
        triggerOf(r).setAttribute('aria-expanded', 'true');
        r.classList.add('is-open');
        const selected = optionsOf(r).find(o => o.getAttribute('aria-selected') === 'true');
        setActive(r, selected || optionsOf(r)[0]);
        triggerOf(r).focus({ preventScroll: true });
    }

    function close(r, focusTrigger) {
        const tr = triggerOf(r);
        listboxOf(r).hidden = true;
        tr.setAttribute('aria-expanded', 'false');
        tr.removeAttribute('aria-activedescendant');
        r.classList.remove('is-open');
        for (const o of optionsOf(r)) o.classList.remove('is-active');
        if (focusTrigger) tr.focus({ preventScroll: true });
    }

    function selectOption(opt) {
        if (opt.getAttribute('aria-selected') === 'true') return;
        document.cookie = `${COOKIE}=${opt.dataset.value}; path=/; max-age=${ONE_YEAR}; samesite=lax`;
        const url = new URL(location.href);
        url.searchParams.delete('page');
        url.hash = '';
        location.assign(url);
    }

    function move(r, delta) {
        const opts = optionsOf(r);
        const cur = activeOption(r);
        let idx = cur ? opts.indexOf(cur) : -1;
        idx = Math.max(0, Math.min(opts.length - 1, idx + delta));
        setActive(r, opts[idx]);
    }

    let typeBuffer = '';
    let typeTimer = null;
    function typeAhead(r, ch) {
        clearTimeout(typeTimer);
        typeBuffer += ch.toLowerCase();
        typeTimer = setTimeout(() => { typeBuffer = ''; }, 500);
        const match = optionsOf(r).find(o => o.textContent.trim().toLowerCase().startsWith(typeBuffer));
        if (!match) return;
        if (isOpen(r)) setActive(r, match);
        else selectOption(match);
    }

    document.addEventListener('click', function (event) {
        const r = root();
        if (!r) return;
        const target = event.target;

        const opt = target.closest && target.closest('[role="option"]');
        if (opt && r.contains(opt)) {
            selectOption(opt);
            close(r, true);
            return;
        }

        const trg = target.closest && target.closest('[data-catalog-sort-trigger]');
        if (trg && r.contains(trg)) {
            if (isOpen(r)) close(r, true); else open(r);
            return;
        }

        if (isOpen(r) && !r.contains(target)) close(r, false);
    });

    document.addEventListener('keydown', function (event) {
        const r = root();
        if (!r || !r.contains(document.activeElement)) return;

        const opened = isOpen(r);
        switch (event.key) {
            case 'ArrowDown':
                event.preventDefault();
                if (!opened) open(r); else move(r, 1);
                break;
            case 'ArrowUp':
                event.preventDefault();
                if (!opened) open(r); else move(r, -1);
                break;
            case 'Home':
                if (opened) { event.preventDefault(); setActive(r, optionsOf(r)[0]); }
                break;
            case 'End':
                if (opened) { event.preventDefault(); const o = optionsOf(r); setActive(r, o[o.length - 1]); }
                break;
            case 'Enter':
            case ' ':
            case 'Spacebar':
                event.preventDefault();
                if (!opened) { open(r); }
                else { const a = activeOption(r); if (a) selectOption(a); close(r, true); }
                break;
            case 'Escape':
                if (opened) { event.preventDefault(); close(r, true); }
                break;
            case 'Tab':
                if (opened) {
                    const a = activeOption(r);
                    if (a) selectOption(a);
                    close(r, false);
                }
                break;
            default:
                if (event.key.length === 1 && /\S/.test(event.key) && !event.ctrlKey && !event.metaKey && !event.altKey) {
                    event.preventDefault();
                    typeAhead(r, event.key);
                }
                break;
        }
    });
})();
