// Přetahování řádků (hráči ve hrách): podržet ~0,3 s, táhnout – nad jiným řádkem se hned přesune.
// Pohyb prstem dřív než za 0,3 s = normální posouvání stránky.
window.dzReorder = {
    attach: function (el, ref) {
        if (!el || el._dzReorder) return;
        el._dzReorder = true;
        var timer = null, dragging = false, from = -1, startY = 0;

        function rowAt(y) {
            var rows = el.querySelectorAll('[data-i]');
            for (var k = 0; k < rows.length; k++) {
                var b = rows[k].getBoundingClientRect();
                if (y >= b.top && y <= b.bottom) return +rows[k].dataset.i;
            }
            return -1;
        }
        function end() {
            clearTimeout(timer);
            timer = null;
            if (dragging) {
                dragging = false;
                ref.invokeMethodAsync('DragEnd');
            }
        }

        el.addEventListener('pointerdown', function (e) {
            var row = e.target.closest('[data-i]');
            if (!row || e.target.closest('button')) return;
            startY = e.clientY;
            from = +row.dataset.i;
            clearTimeout(timer);
            timer = setTimeout(function () {
                timer = null;
                dragging = true;
                if (navigator.vibrate) navigator.vibrate(15);
                ref.invokeMethodAsync('DragStart', from);
            }, 300);
        });
        el.addEventListener('pointermove', function (e) {
            if (!dragging) {
                if (timer && Math.abs(e.clientY - startY) > 8) { clearTimeout(timer); timer = null; }   // posouvá stránku
                return;
            }
            e.preventDefault();
            var to = rowAt(e.clientY);
            if (to >= 0 && to !== from) {
                ref.invokeMethodAsync('DragMove', from, to);
                from = to;
            }
        });
        el.addEventListener('pointerup', end);
        el.addEventListener('pointercancel', end);
        // při tažení stránka nesmí jet s prstem
        el.addEventListener('touchmove', function (e) { if (dragging) e.preventDefault(); }, { passive: false });
        el.addEventListener('contextmenu', function (e) { if (dragging || timer) e.preventDefault(); });
    }
};

// Terč u šipek (kalkulačka 🧮): ťuknutí → souřadnice plátna (0–size) → .NET BoardTap.
window.dzBoard = {
    attach: function (el, ref, size) {
        if (!el || el._dzBoard) return;
        el._dzBoard = true;
        el.addEventListener('click', function (e) {
            // terč je čtverec uprostřed plochy (viewBox „meet“) – přepočet i s okraji
            var r = el.getBoundingClientRect();
            var k = Math.min(r.width, r.height) / size;
            var ox = (r.width - size * k) / 2, oy = (r.height - size * k) / 2;
            ref.invokeMethodAsync('BoardTap', (e.clientX - r.left - ox) / k, (e.clientY - r.top - oy) / k);
        });
    }
};
