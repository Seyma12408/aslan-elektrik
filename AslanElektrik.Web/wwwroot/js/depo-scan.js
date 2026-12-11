/* Aslaneroğlu Saha & Depo — barkod ekranı
 * Telefon kamerası ve fotoğraf (BarcodeDetector: Android Chrome'da yerleşik, diğerlerinde zxing WebAssembly),
 * USB/Bluetooth okuyucu (klavye gibi yazar + Enter) ve elle giriş.
 *
 * Akış: okut → ürün kartı (bu yerde / tüm stok) → miktar → işlem → kart güncel stokla kalır.
 * Hızlı mod: her okutmada 1 birim otomatik işlenir.
 */
(function () {
    "use strict";
    const $ = (s, r = document) => r.querySelector(s);
    const app = $("#scanApp");
    if (!app) return;
    const locationId = +app.dataset.location;
    const jobId = app.dataset.job ? +app.dataset.job : null;
    const result = $("#result"), manualForm = $("#manualForm"), manualInput = $("#manualInput");
    const camBtn = $("#camBtn"), camNote = $("#camNote"), readerEl = $("#reader"), tpl = $("#tplProduct");
    const quick = $("#quick"), quickBox = $("#quickBox"), toBox = $("#toBox"), toLoc = $("#toLoc"), hint = $("#modeHint");
    const MODES = ["bak", "cikis", "giris", "aktar", "sayim"];
    let mode = jobId ? "is" : (MODES.includes(localStorage.getItem("ae-scan-mode")) ? localStorage.getItem("ae-scan-mode") : "bak");

    const fmt = (n) => Number(n).toLocaleString("tr-TR", { maximumFractionDigits: 3 });
    const parseNum = (v) => { const s = String(v ?? "").replace(/\s/g, "").replace(",", "."); if (s === "") return null; const n = Number(s); return Number.isFinite(n) ? n : null; };
    const fmtInput = (n) => String(Math.round(n * 1000) / 1000).replace(".", ",");
    const LABEL = { giris: "Stoğa ekle (giriş)", cikis: "Stoktan düş (çıkış)", sayim: "Sayımı kaydet", aktar: "Aktar", is: "İşe ekle (stoktan düş)" };
    const DONE = { giris: "Stoğa eklendi", cikis: "Stoktan düşüldü", sayim: "Sayım kaydedildi", aktar: "Aktarıldı", is: "İşe eklendi" };
    const HINT = {
        bak: "🔎 <b>Sorgula:</b> Okuttuğunuz ürünün <b>elinizde kaç tane olduğunu</b> ve hangi depoda / araçta durduğunu gösterir. Stok değişmez.",
        cikis: "📤 <b>Çıkış:</b> Depodan alınan / kullanılan malzeme. Okuttuğunuz miktar bu yerin stoğundan <b>düşer</b>.",
        giris: "📥 <b>Giriş:</b> Gelen malzeme. Okuttuğunuz miktar bu yerin stoğuna <b>eklenir</b>.",
        aktar: "🔁 <b>Aktar:</b> Malzeme bir yerden diğerine taşınır (ör. depodan araca). Toplam stok değişmez.",
        sayim: "🧮 <b>Sayım:</b> Raftaki gerçek miktarı yazın; sistemdeki stok bu sayıya <b>eşitlenir</b>.",
    };
    const CLS = { giris: "giris", cikis: "cikis", sayim: "sayim", aktar: "aktar", is: "cikis" };

    /* ---------- Mod seçimi ---------- */
    function applyMode() {
        document.querySelectorAll("[data-mode]").forEach((x) => x.classList.toggle("is-active", x.dataset.mode === mode));
        if (hint) hint.innerHTML = HINT[mode] || "";
        if (toBox) toBox.hidden = mode !== "aktar";
        quickBox.hidden = mode === "sayim" || mode === "bak";
        if (mode === "sayim") quick.checked = false;
    }
    document.querySelectorAll("[data-mode]").forEach((b) => b.addEventListener("click", () => {
        mode = b.dataset.mode; localStorage.setItem("ae-scan-mode", mode);
        applyMode();
        if (current) renderProduct(current);
    }));
    quick.checked = !jobId && localStorage.getItem("ae-scan-quick") === "1" && mode !== "sayim";
    quick.addEventListener("change", () => localStorage.setItem("ae-scan-quick", quick.checked ? "1" : "0"));
    applyMode();

    /* ---------- Geri bildirim ---------- */
    let audio;
    function beep(ok = true) {
        try {
            audio = audio || new (window.AudioContext || window.webkitAudioContext)();
            const o = audio.createOscillator(), g = audio.createGain();
            o.frequency.value = ok ? 1250 : 300; g.gain.value = 0.12;
            o.connect(g).connect(audio.destination); o.start(); o.stop(audio.currentTime + (ok ? 0.09 : 0.25));
        } catch { /* ses yok */ }
        if (navigator.vibrate) navigator.vibrate(ok ? 60 : [80, 60, 80]);
    }

    /* ---------- Ürün sorgulama ---------- */
    let current = null, busy = false;
    async function lookup({ barcode, id }, { auto = true, done = null } = {}) {
        barcode = (barcode || "").trim();
        if (!barcode && !id) return;
        result.innerHTML = '<div class="card"><div class="empty">Aranıyor…</div></div>';
        const qs = id ? `id=${encodeURIComponent(id)}` : `barkod=${encodeURIComponent(barcode)}`;
        try {
            const res = await fetch(`/depo/api/urun?${qs}&konum=${locationId}`, { credentials: "same-origin" });
            if (res.status === 401 || res.redirected) { location.href = location.pathname.startsWith("/panel") ? "/panel/giris?returnUrl=" + encodeURIComponent(location.pathname) : "/depo/giris?returnUrl=/depo/tara"; return; }
            if (res.status === 404) { beep(false); renderNotFound(barcode); return; }
            if (!res.ok) throw new Error("Sunucu hatası (" + res.status + ")");
            const p = await res.json();
            if (p.archived) { beep(false); renderArchived(p); return; }
            beep(true);
            renderProduct(p, done);
            if (auto && quick.checked && mode !== "sayim" && mode !== "bak") move({ qty: 1 });
            else if (mode === "bak") resumeSoon(2500); // sorgu: kamera kısa süre sonra sıradaki ürünü okumaya devam eder
        } catch (e) {
            result.innerHTML = "";
            beep(false);
            vpToast("Bağlantı hatası: " + e.message, "err");
            resumeSoon(1500);
        }
    }

    async function searchProducts(q) {
        q = (q || "").trim();
        if (q.length < 2) return [];
        try { const r = await fetch(`/depo/api/ara?q=${encodeURIComponent(q)}`, { credentials: "same-origin" }); return r.ok ? await r.json() : []; } catch { return []; }
    }
    function renderPick(ul, items, onPick, actionText) {
        ul.replaceChildren();
        if (!items.length) { const li = document.createElement("li"); li.className = "pick__empty"; li.textContent = "Eşleşen ürün yok."; ul.appendChild(li); return; }
        items.forEach((it) => {
            const li = document.createElement("li"), b = document.createElement("button"); b.type = "button";
            const t = document.createElement("strong"); t.textContent = it.name;
            const sub = document.createElement("small"); sub.textContent = [it.barcode || "barkodsuz", it.brand, `toplam ${fmt(it.total)} ${it.unit}`].filter(Boolean).join(" · ");
            const a = document.createElement("span"); a.className = "pick__go"; a.textContent = actionText;
            b.append(t, sub, a); b.addEventListener("click", () => onPick(it)); li.appendChild(b); ul.appendChild(li);
        });
    }
    function renderArchived(p) {
        current = null;
        const card = document.createElement("div"); card.className = "pcard pcard--new";
        card.innerHTML = `<div class="pcard__new-head"><i class="fas fa-archive"></i><div><h2></h2><div class="pcard__meta mono"></div></div></div>
            <p class="small" style="margin:0 0 10px">Bu barkod <b>arşive kaldırılmış</b> bir ürüne ait. Yeniden kullanmak için arşivden çıkarın.</p>
            <div class="form-grid"></div>`;
        card.querySelector("h2").textContent = p.name;
        card.querySelector(".pcard__meta").textContent = p.barcode || "";
        const g = card.querySelector(".form-grid");
        if (p.canRestore) {
            const b = document.createElement("button"); b.className = "btn btn--primary"; b.type = "button"; b.style.height = "50px";
            b.innerHTML = '<i class="fas fa-undo"></i> Arşivden çıkar ve devam et';
            b.addEventListener("click", async () => {
                b.disabled = true;
                try { await vpFetch(`/depo/api/urun/${p.id}/geri-al`, {}); vpToast("Ürün arşivden çıkarıldı"); lookup({ id: p.id }, { auto: false }); }
                catch (e) { vpToast(e.message, "err"); b.disabled = false; }
            });
            g.appendChild(b);
        } else {
            const m = document.createElement("p"); m.className = "small muted"; m.textContent = "Arşivden çıkarmak için ofise bildirin."; g.appendChild(m);
        }
        const n = document.createElement("button"); n.className = "btn"; n.type = "button"; n.dataset.next = ""; n.textContent = "Vazgeç"; g.appendChild(n);
        result.replaceChildren(card);
        card.scrollIntoView({ behavior: "smooth", block: "start" });
        resumeSoon(4000);
    }

    const CATS = ["Kablo", "Anahtar & Priz", "Sigorta & Pano", "Aydınlatma", "Boru & Kanal", "Topraklama", "Zayıf Akım", "Sarf", "Diğer"];
    function renderNotFound(barcode) {
        current = null;
        const card = document.createElement("div");
        card.className = "pcard pcard--new";
        card.innerHTML = `<div class="pcard__new-head"><i class="fas fa-plus-circle"></i><div><h2>Yeni malzeme: bu barkod henüz kayıtlı değil</h2><div class="pcard__meta mono"></div></div></div>
            <p class="small" style="margin:0 0 10px">Ürünün adını ve <b>şu an elinizde kaç tane olduğunu</b> yazıp kaydedin. Ürün stok listesine eklenir, miktar seçili yerin stoğuna girer. Bir dahaki okutmada ürün tanınır.</p>
            <div class="form-grid">
              <label class="field"><span>Ürün adı *</span><input data-f="name" class="input" maxlength="200" placeholder="ör. Viko 2'li priz" autocomplete="off"></label>
              <label class="field span-6"><span>Kategori</span><select data-f="cat" class="input"><option value="">— Seçin —</option>${CATS.map((c) => `<option>${c}</option>`).join("")}</select></label>
              <label class="field span-6"><span>Birim</span><select data-f="unit" class="input"><option>adet</option><option>m</option><option>paket</option><option>kutu</option><option>top</option><option>kg</option></select></label>
              <label class="field span-6"><span>Elimizdeki miktar</span><input data-f="qty" class="input" inputmode="decimal" placeholder="ör. 10"></label>
              <label class="field span-6"><span>Satış fiyatı ₺</span><input data-f="price" class="input" inputmode="decimal" placeholder="isteğe bağlı"></label>
              <button class="btn btn--primary" type="button" data-create style="height:50px"><i class="fas fa-save"></i> Ürünü kaydet ve stoğa ekle</button>
              <button class="btn" type="button" data-next>Vazgeç</button>
            </div>
            <details class="pcard__link">
              <summary><i class="fas fa-link"></i> Bu ürün zaten listede mi? Barkodu mevcut ürüne bağla</summary>
              <p class="small muted" style="margin:6px 0">Barkodsuz eklenmiş bir ürünse adını yazıp seçin; bu barkod o ürüne kaydedilir ve bundan sonra okutunca tanınır.</p>
              <input class="input" data-f="find" placeholder="Ürün adı veya marka yazın" autocomplete="off">
              <ul class="pick" data-f="found"></ul>
            </details>`;
        card.querySelector(".pcard__meta").textContent = barcode;
        result.replaceChildren(card);
        card.querySelector("[data-f=name]").focus();
        card.scrollIntoView({ behavior: "smooth", block: "start" });
        const save = async () => {
            const name = card.querySelector("[data-f=name]").value.trim();
            if (name.length < 2) { vpToast("Ürün adını yazın", "err"); card.querySelector("[data-f=name]").focus(); return; }
            const initial = parseNum(card.querySelector("[data-f=qty]").value) || 0;
            const price = parseNum(card.querySelector("[data-f=price]").value);
            if (initial < 0 || (price !== null && price < 0)) { vpToast("Değerler negatif olamaz", "err"); return; }
            const btn = card.querySelector("[data-create]"); btn.disabled = true;
            try {
                const unit = card.querySelector("[data-f=unit]").value;
                const r = await vpFetch("/depo/api/urun", { barcode, name, unit, category: card.querySelector("[data-f=cat]").value || null, sellPrice: price, initialQty: initial, locationId });
                beep(true);
                const msg = initial > 0 ? `Ürün kaydedildi · ${fmt(initial)} ${unit} stoğa eklendi` : "Ürün kaydedildi";
                vpToast(msg);
                lookup({ id: r.id }, { auto: false, done: { ok: true, text: msg } });
            } catch (e) { vpToast(e.message, "err"); btn.disabled = false; }
        };
        card.querySelector("[data-create]").addEventListener("click", save);
        const findEl = card.querySelector("[data-f=find]"), found = card.querySelector("[data-f=found]");
        let ft = 0;
        findEl.addEventListener("input", () => {
            clearTimeout(ft);
            ft = setTimeout(async () => {
                const items = await searchProducts(findEl.value);
                renderPick(found, items, async (it) => {
                    const msg = it.barcode ? `“${it.name}” ürününün barkodu (${it.barcode}) ${barcode} olarak değiştirilsin mi?` : `${barcode} barkodu “${it.name}” ürününe bağlansın mı?`;
                    if (!confirm(msg)) return;
                    try {
                        await vpFetch(`/depo/api/urun/${it.id}/barkod`, { barcode });
                        beep(true); vpToast("Barkod ürüne bağlandı");
                        lookup({ id: it.id }, { auto: false, done: { ok: true, text: "Barkod bu ürüne bağlandı. Bundan sonra okutunca tanınır." } });
                    } catch (e) { vpToast(e.message, "err"); }
                }, "Bu ürüne bağla");
            }, 250);
        });
        card.querySelectorAll("input").forEach((i) => i.addEventListener("keydown", (e) => { if (e.key === "Enter") { e.preventDefault(); save(); } }));
    }

    function renderProduct(p, done = null) {
        current = p;
        const node = tpl.content.cloneNode(true);
        const f = (n) => node.querySelector(`[data-f="${n}"]`);
        f("name").textContent = p.name;
        f("meta").textContent = [p.barcode, p.brand, p.category, p.shelf ? "Raf " + p.shelf : null].filter(Boolean).join(" · ");
        f("hereLbl").textContent = "BU YERDE" + (p.hereName ? " · " + p.hereName : "");
        f("here").textContent = `${fmt(p.here)} ${p.unit}`;
        f("total").textContent = `${fmt(p.total)} ${p.unit}`;
        if (p.here <= 0) f("here").classList.add("bad");
        if (p.lowTotal) f("total").classList.add("bad");

        const warns = [];
        if (p.here < 0) warns.push("Bu yerde stok eksiye düşmüş. Sayım yapılması önerilir.");
        if (p.lowTotal) warns.push(`Tüm stok kritik seviyede (en az ${fmt(p.minStock)} ${p.unit} olmalı). Sipariş listesine düştü.`);
        else if (p.lowHere) warns.push("Bu yerdeki stok kritik seviyenin altında.");
        if (warns.length) { f("warn").hidden = false; f("warn").textContent = "⚠️ " + warns.join(" "); }

        // Ürün nerede, kaç tane: bütün depo ve araçlar
        const lv = f("levels");
        (p.levels || []).forEach((l) => {
            const row = document.createElement("div"); row.className = "pcard__lv" + (l.id === locationId ? " is-here" : "");
            const n = document.createElement("span"); n.textContent = (l.vehicle ? "🚐 " : "🏬 ") + l.name + (l.id === locationId ? " (burası)" : "");
            const q = document.createElement("b"); q.textContent = `${fmt(l.qty)} ${p.unit}`; if (l.qty < 0) q.className = "bad";
            row.append(n, q); lv.appendChild(row);
        });
        if (!(p.levels || []).length) lv.textContent = "Hiçbir depoda ya da araçta stoğu yok.";

        if (done) { f("done").hidden = false; f("done").className = "pcard__done " + (done.ok ? "ok" : "err"); f("done").textContent = (done.ok ? "✔ " : "✖ ") + done.text; }

        f("qlabel").textContent = mode === "sayim" ? `Rafta saydığınız miktar (${p.unit})` : `Miktar (${p.unit})`;
        if (mode === "sayim") f("qty").value = fmtInput(Math.max(0, p.here));
        const go = node.querySelector("[data-go]");
        go.textContent = mode === "aktar" && toLoc?.selectedOptions[0] ? `${LABEL.aktar} → ${toLoc.selectedOptions[0].textContent.trim()}` : LABEL[mode];
        go.classList.add(CLS[mode]);

        const hist = f("hist");
        (p.recent || []).forEach((m) => {
            const li = document.createElement("li");
            const sign = m.qty > 0 ? "+" : "";
            li.textContent = `${m.type} ${sign}${fmt(m.qty)} · ${m.location ?? ""} · kalan ${fmt(m.after)} · ${m.user ?? ""} · ${m.ago}`;
            hist.appendChild(li);
        });
        if (!(p.recent || []).length) f("histbox").hidden = true;

        if (mode === "bak") node.querySelectorAll("[data-act]").forEach((x) => x.remove()); // sorgu: yalnızca bilgi
        result.replaceChildren(node);
        const qty = result.querySelector("[data-f=qty]");
        if (!qty) { if (!(running && mode === "bak")) result.scrollIntoView({ behavior: "smooth", block: "start" }); return; }
        result.querySelectorAll("[data-step]").forEach((b) => b.addEventListener("click", () => {
            qty.value = fmtInput(Math.max(0, (parseNum(qty.value) || 0) + Number(b.dataset.step)));
        }));
        result.querySelector("[data-go]").addEventListener("click", () => move());
        qty.addEventListener("keydown", (e) => { if (e.key === "Enter") { e.preventDefault(); move(); } });
        if (!("ontouchstart" in window)) qty.select();
        // Hızlı modda kamera açıkken ekran kaymaz: art arda okutmaya devam edilir, sonuç bildirimde görünür
        if (!(running && quick.checked)) result.scrollIntoView({ behavior: "smooth", block: "start" });
    }

    async function move({ qty: forced = null, force = false } = {}) {
        if (!current || busy) return;
        const qtyEl = result.querySelector("[data-f=qty]"), noteEl = result.querySelector("[data-f=note]");
        const qty = forced ?? parseNum(qtyEl.value);
        if (qty === null || qty < 0 || (mode !== "sayim" && qty === 0)) { vpToast("Geçerli bir miktar girin", "err"); qtyEl.focus(); return; }
        if (mode === "sayim" && !confirm(`Bu yerdeki stok ${fmt(qty)} ${current.unit} olarak ayarlansın mı?\n(Şu an sistemde ${fmt(current.here)} görünüyor.)`)) return;
        let to = null;
        if (mode === "aktar") {
            to = toLoc ? +toLoc.value : 0;
            if (!to) { vpToast("Aktarılacak yeri seçin", "err"); return; }
        }
        const btn = result.querySelector("[data-go]");
        busy = true; btn.disabled = true;
        const before = current;
        try {
            const res = await fetch("/depo/api/hareket", {
                method: "POST", credentials: "same-origin",
                headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": document.querySelector('meta[name="csrf"]').content },
                body: JSON.stringify({ productId: current.id, locationId, type: mode === "is" ? "cikis" : mode, qty, note: noteEl.value, force, jobId, toLocationId: to }),
            });
            const data = await res.json().catch(() => ({}));
            busy = false;
            if (res.status === 409 && data.needsForce) {
                btn.disabled = false;
                if (confirm(`${data.error}\nYine de devam edilsin mi? (stok eksiye düşer)`)) return move({ qty, force: true });
                return;
            }
            if (!res.ok) throw new Error(data.error || "İşlem başarısız");
            beep(true);
            const sign = mode === "giris" ? "+" : mode === "sayim" ? "=" : "−";
            const text = mode === "sayim"
                ? `${DONE.sayim}: ${fmt(before.here)} → ${fmt(data.here)} ${data.unit}`
                : `${DONE[mode]}: ${sign}${fmt(qty)} ${data.unit} · bu yerde şimdi ${fmt(data.here)}`;
            vpToast(text);
            addRecent(qty, data, before);
            renderProduct(data, { ok: true, text });
            resumeSoon(1200);
        } catch (e) {
            busy = false;
            beep(false); vpToast(e.message, "err");
            renderProduct(before, { ok: false, text: e.message });
            resumeSoon(2500);
        }
    }

    function addRecent(qty, p, before) {
        const list = $("#recent");
        list.querySelector(".empty")?.remove();
        const li = document.createElement("li");
        li.className = mode === "giris" ? "in" : mode === "sayim" ? "cnt" : mode === "aktar" ? "trf" : "out";
        const b = document.createElement("b");
        b.textContent = (mode === "giris" ? "+" : mode === "sayim" ? "=" : "−") + fmt(mode === "sayim" ? p.here : qty);
        const d = document.createElement("div"); d.className = "list__main";
        const t = document.createElement("span"); t.className = "list__title"; t.textContent = p.name;
        const s = document.createElement("div"); s.className = "list__sub";
        s.textContent = `${DONE[mode]} · kalan ${fmt(p.here)} ${p.unit} · şimdi`;
        d.append(t, s); li.append(b, d); list.prepend(li);
        while (list.children.length > 12) list.lastElementChild.remove();
    }

    /* ---------- Elle giriş / USB okuyucu ---------- */
    manualForm.addEventListener("submit", (e) => {
        e.preventDefault();
        const code = manualInput.value.trim();
        if (!code) return;
        manualInput.value = "";
        // Harf içeriyorsa barkod değil, ürün adıdır: eşleşen ürünler listelenir
        if (/[^\d\s-]/.test(code) && !/^[A-Z0-9-]{4,}$/.test(code)) nameSearch(code);
        else lookup({ barcode: code.replace(/\s+/g, "") });
    });
    async function nameSearch(q) {
        result.innerHTML = '<div class="card"><div class="empty">Aranıyor…</div></div>';
        const items = await searchProducts(q);
        const card = document.createElement("div"); card.className = "pcard";
        const h = document.createElement("h2"); h.textContent = `“${q}” için sonuçlar`;
        const ul = document.createElement("ul"); ul.className = "pick";
        card.append(h, ul);
        renderPick(ul, items, (it) => lookup({ id: it.id }, { auto: false }), "Aç");
        result.replaceChildren(card);
        card.scrollIntoView({ behavior: "smooth", block: "start" });
    }
    let buf = "", lastKey = 0;
    document.addEventListener("keydown", (e) => {
        if (e.target.matches?.("input, textarea, select")) return;
        const now = performance.now();
        if (now - lastKey > 60) buf = "";
        lastKey = now;
        if (e.key === "Enter" && buf.length >= 4) { e.preventDefault(); lookup({ barcode: buf }); buf = ""; }
        else if (e.key.length === 1) buf += e.key;
    });

    /* ---------- Barkod okuma motoru ----------
     * 1) Telefonun kendi okuyucusu (Android Chrome'da BarcodeDetector) varsa önce o denenir.
     * 2) zxing (WebAssembly, kendi sunucumuzdan) üç farklı eşikleme yöntemiyle çalışır: soluk, çizik,
     *    parlak ya da gölgeli etiketlerde birinin tutmaması diğerinin tutmasını engellemez.
     * 3) Fotoğrafta çizgiler hiç çözülemezse barkodun altındaki rakamlar okunur (OCR) ve
     *    yalnızca kontrol hanesi tutan bir EAN/UPC numarası kabul edilir — yanlış ürün açılmaz.
     */
    const ZX = window.ZXingWASM;
    ZX?.prepareZXingModule?.({
        overrides: { locateFile: (p, pre) => p.endsWith(".wasm") ? "/lib/barcode-detector/zxing_reader.wasm" : pre + p },
        fireImmediately: true, // motor sayfa açılırken hazırlanır: ilk okutmada bekleme olmaz
    });
    const ZX_FORMATS = ["EAN-13", "EAN-8", "UPC-A", "UPC-E", "Code128", "Code39", "Code93", "ITF", "Codabar", "QRCode", "DataMatrix"];
    const BINARIZERS = ["LocalAverage", "FixedThreshold", "GlobalHistogram"];
    // Bu türlerde kontrol hanesi yok/zayıf: kamerada iki kez üst üste aynı okununca kabul edilir
    const WEAK = new Set(["Code39", "Code93", "ITF", "Codabar", "code_39", "code_93", "itf", "codabar"]);
    let nativeDet = null, nativeTried = false;
    async function getNative() {
        if (nativeTried) return nativeDet;
        nativeTried = true;
        try {
            if ("BarcodeDetector" in window) {
                const sup = await BarcodeDetector.getSupportedFormats();
                const want = ["ean_13", "ean_8", "upc_a", "upc_e", "code_128", "code_39", "code_93", "itf", "codabar", "qr_code", "data_matrix"].filter((f) => sup.includes(f));
                if (want.length) nativeDet = new BarcodeDetector({ formats: want });
            }
        } catch { nativeDet = null; }
        return nativeDet;
    }
    async function nativeRead(src) {
        const d = await getNative(); if (!d) return null;
        try { const r = await d.detect(src); const x = r.find((z) => z.rawValue); return x ? { text: x.rawValue, format: x.format } : null; } catch { return null; }
    }
    async function zxRead(imageData, binarizer, extra) {
        if (!ZX) return null;
        try {
            const r = await ZX.readBarcodes(imageData, { formats: ZX_FORMATS, tryHarder: true, binarizer, maxNumberOfSymbols: 1, ...extra });
            const x = r.find((z) => z.isValid && z.text); return x ? { text: x.text, format: x.format } : null;
        } catch { return null; }
    }
    /** Görüntüyü gri tonlayıp kontrastını açar (soluk/gölgeli/parlak etiketler için). */
    function stretch(id) {
        const s = id.data, n = s.length / 4, g = new Uint8ClampedArray(n), hist = new Uint32Array(256);
        for (let i = 0; i < n; i++) { const v = (s[i * 4] * 77 + s[i * 4 + 1] * 150 + s[i * 4 + 2] * 29) >> 8; g[i] = v; hist[v]++; }
        let lo = 0, hi = 255, acc = 0;
        for (; lo < 255; lo++) { acc += hist[lo]; if (acc > n * 0.02) break; }
        acc = 0; for (; hi > 0; hi--) { acc += hist[hi]; if (acc > n * 0.02) break; }
        const k = 255 / Math.max(16, hi - lo), o = new ImageData(id.width, id.height), d = o.data;
        for (let i = 0; i < n; i++) { const v = (g[i] - lo) * k; d[i * 4] = d[i * 4 + 1] = d[i * 4 + 2] = v; d[i * 4 + 3] = 255; }
        return o;
    }
    function toImageData(src, sx, sy, sw, sh, maxW) {
        const k = Math.min(1, maxW / sw), c = document.createElement("canvas");
        c.width = Math.max(1, Math.round(sw * k)); c.height = Math.max(1, Math.round(sh * k));
        const x = c.getContext("2d", { willReadFrequently: true });
        x.imageSmoothingQuality = "high"; x.drawImage(src, sx, sy, sw, sh, 0, 0, c.width, c.height);
        return x.getImageData(0, 0, c.width, c.height);
    }
    /** EAN-13 / EAN-8 / UPC-A kontrol hanesi doğru mu? */
    function gtinOk(code) {
        if (!/^(\d{8}|\d{12}|\d{13})$/.test(code)) return false;
        const d = code.split("").map(Number), last = d.pop();
        let sum = 0; d.reverse().forEach((v, i) => { sum += v * (i % 2 === 0 ? 3 : 1); });
        return (10 - (sum % 10)) % 10 === last;
    }

    /* ---------- Kamera ----------
     * Her karede ekrandaki çerçevenin içi tam çözünürlükte taranır (küçük barkodlar da okunur);
     * eşikleme yöntemi kareden kareye değişir, ara sıra bütün kare de taranır.
     */
    let stream = null, video = null, running = false, paused = false, lastCode = "", lastSeen = 0, resumeTimer = 0, loopTimer = 0, torchOn = false, scanning = false;
    let frameNo = 0, pending = "", slowTimer = 0, scanSince = 0, ocrBusy = false, lastOcr = 0;
    const torchBtn = $("#torchBtn");
    function setCam(on) {
        camBtn.querySelector("span").textContent = on ? "Kamerayı kapat" : "Kamerayla okut"; camBtn.classList.toggle("is-on", on);
        if (!on && torchBtn) { torchBtn.hidden = true; torchOn = false; torchBtn.classList.remove("is-on"); }
    }
    function camError(text) { readerEl.hidden = true; camNote.hidden = false; camNote.textContent = text; }
    async function startCamera() {
        if (!window.isSecureContext || !navigator.mediaDevices?.getUserMedia) { camError("Kamera yalnızca https bağlantıda çalışır. Barkodu elle yazabilir veya “Fotoğraf seçerek okut” düğmesini kullanabilirsiniz."); return; }
        if (!ZX && !(await getNative())) { camError("Bu tarayıcıda canlı okuma desteklenmiyor. “Fotoğraf seçerek okut” düğmesini kullanın."); return; }
        try {
            stream = await navigator.mediaDevices.getUserMedia({ audio: false, video: { facingMode: { ideal: "environment" }, width: { ideal: 1920 }, height: { ideal: 1080 } } });
        } catch (err) {
            camError(err?.name === "NotAllowedError"
                ? "Kamera izni verilmedi. Tarayıcı / telefon ayarlarından bu siteye kamera izni verip sayfayı yenileyin."
                : "Kamera açılamadı (" + (err?.message || err) + "). “Fotoğraf seçerek okut” düğmesini deneyin.");
            return;
        }
        const track = stream.getVideoTracks()[0];
        const caps = track.getCapabilities?.() || {};
        try { if (caps.focusMode?.includes("continuous")) await track.applyConstraints({ advanced: [{ focusMode: "continuous" }] }); } catch { /* */ }
        // Telefon kameraları çok yakında netleyemez: hafif yakınlaştırma ile barkod biraz uzaktan, net okunur
        try { if (caps.zoom && caps.zoom.max >= 1.5 && "ontouchstart" in window) await track.applyConstraints({ advanced: [{ zoom: Math.min(caps.zoom.max, 1.8) }] }); } catch { /* */ }
        video = document.createElement("video");
        video.setAttribute("playsinline", ""); video.setAttribute("autoplay", ""); video.muted = true;
        video.srcObject = stream;
        const guide = document.createElement("div"); guide.className = "scan-guide";
        const tip = document.createElement("div"); tip.className = "scan-tip"; tip.hidden = true;
        tip.textContent = "Okunmuyor mu? Barkodu çerçeveye yatay getirin, 15–20 cm uzaklıkta tutun, parlama varsa telefonu hafif eğin.";
        readerEl.replaceChildren(video, guide, tip);
        readerEl.hidden = false; camNote.hidden = true;
        try { await video.play(); } catch { /* iOS: autoplay ile oynar */ }
        running = true; paused = false; setCam(true);
        try {
            if (torchBtn && caps.torch) {
                torchBtn.hidden = false;
                torchBtn.onclick = async () => { try { torchOn = !torchOn; await track.applyConstraints({ advanced: [{ torch: torchOn }] }); torchBtn.classList.toggle("is-on", torchOn); } catch { /* */ } };
            }
        } catch { /* */ }
        readerEl.scrollIntoView({ behavior: "smooth", block: "start" });
        scanSince = Date.now();
        armSlowTip();
        loop();
    }
    function armSlowTip() {
        clearTimeout(slowTimer);
        const tip = readerEl.querySelector(".scan-tip"); if (tip) tip.hidden = true;
        slowTimer = setTimeout(() => { const t = readerEl.querySelector(".scan-tip"); if (t && running && !paused) t.hidden = false; }, 6000);
    }
    async function readFrame() {
        const vw = video.videoWidth, vh = video.videoHeight, n = frameNo++;
        // 1) Telefonun kendi okuyucusu (varsa) bütün karede
        if (nativeDet || !nativeTried) { const r = await nativeRead(video); if (r) return r; }
        if (!ZX) return null;
        // 2) Çerçevenin içi (ekrandaki sarı kutu ile aynı bölge, biraz pay bırakılarak), tam çözünürlük
        const bin = BINARIZERS[n % 3];
        if (n % 4 !== 3) {
            const cw = vw * 0.9, ch = vh * 0.6;
            let id = toImageData(video, (vw - cw) / 2, (vh - ch) / 2, cw, ch, 1600);
            if (n % 6 === 5) id = stretch(id);
            return zxRead(id, bin);
        }
        // 3) Ara sıra bütün kare (barkod çerçevenin dışında tutulduysa)
        return zxRead(toImageData(video, 0, 0, vw, vh, 1280), bin);
    }
    async function loop() {
        if (!running) return;
        if (!paused && !busy && !scanning && video.readyState >= 2 && video.videoWidth) {
            scanning = true;
            try {
                const r = await readFrame();
                if (r && (!WEAK.has(r.format) || r.text === pending)) { pending = ""; onScan(r.text); }
                else if (r) pending = r.text; // zayıf tür: bir sonraki karede teyit
                // Barkod kameradan çekildi: aynı ürün yeniden okutulabilir (tutulduğu sürece tekrar sayılmaz)
                else if (lastCode && Date.now() - lastSeen > 700) lastCode = "";
                if (!r) camDigits();
            } catch { /* kare atlanır */ }
            scanning = false;
        }
        loopTimer = setTimeout(loop, 60);
    }
    /** Barkod 2,5 sn içinde çizgilerden okunamazsa (bulanık / yıpranmış etiket) altındaki rakamlar denenir. */
    function camDigits() {
        const now = Date.now();
        if (ocrBusy || paused || busy || now - scanSince < 2500 || now - lastOcr < 1500 || !video?.videoWidth) return;
        ocrBusy = true; lastOcr = now;
        const c = document.createElement("canvas"); c.width = video.videoWidth; c.height = video.videoHeight;
        c.getContext("2d").drawImage(video, 0, 0);
        decodeDigits(c).then((code) => {
            if (code && running && !paused && !busy) {
                vpToast("Barkod çizgileri net değildi; numara altındaki rakamlardan okundu: " + code + ". Ürünün doğru olduğunu kontrol edin.", "ok");
                onScan(code);
            }
        }).catch(() => { /* OCR yüklenemedi */ }).finally(() => { ocrBusy = false; lastOcr = Date.now(); });
    }
    async function stopCamera() {
        clearTimeout(resumeTimer); clearTimeout(loopTimer); clearTimeout(slowTimer);
        stream?.getTracks().forEach((t) => t.stop());
        stream = null; running = false; paused = false; readerEl.hidden = true; readerEl.replaceChildren(); setCam(false);
    }
    function onScan(code) {
        const same = code === lastCode;
        lastSeen = Date.now();
        if (busy || paused || same) return;
        lastCode = code;
        paused = true; clearTimeout(slowTimer); scanSince = Date.now();
        const tip = readerEl.querySelector(".scan-tip"); if (tip) tip.hidden = true;
        lookup({ barcode: code });
    }
    function resume() { clearTimeout(resumeTimer); if (running) { paused = false; scanSince = Date.now(); armSlowTip(); } }
    /** Kamera açıksa, sonucu bir süre gösterdikten sonra okumaya devam eder (kart ekranda kalır). */
    function resumeSoon(ms) { if (running) { clearTimeout(resumeTimer); resumeTimer = setTimeout(resume, ms); } }
    function scanAgain() {
        result.innerHTML = ""; current = null; lastCode = "";
        if (running) { resume(); readerEl.scrollIntoView({ behavior: "smooth" }); }
        else manualInput.focus();
    }
    camBtn.addEventListener("click", () => (running ? stopCamera() : startCamera()));

    /* ---------- Fotoğraftan okuma ---------- */
    const photoBtn = $("#photoBtn"), photoInput = $("#photoInput");
    const photoLabel = (t) => { const s = photoBtn?.querySelector("span"); if (s) s.textContent = t; };
    async function decodeBarcodeLines(bmp) {
        const W = bmp.width, H = bmp.height;
        const r0 = await nativeRead(bmp); if (r0) return r0.text;
        if (!ZX) return null;
        // 1) Bütün fotoğraf, makul boyutta (çoğu fotoğraf burada okunur)
        const full = toImageData(bmp, 0, 0, W, H, 1600);
        { const r = await zxRead(full, "LocalAverage"); if (r) return r.text; }
        // 2) Barkodun bulunduğu bölge kırpılıp büyütülür; üç eşikleme yöntemi, düz ve kontrastı açılmış
        const box = locateBarcode(bmp);
        if (box) {
            const mx = box.w * 0.15, my = box.h * 0.25;
            const x0 = Math.max(0, box.x - mx), y0 = Math.max(0, box.y - my);
            const cw = Math.min(W - x0, box.w + 2 * mx), ch = Math.min(H - y0, box.h + 2 * my);
            const k = Math.min(3, 1400 / Math.max(cw, 1));
            const c = document.createElement("canvas"); c.width = Math.round(cw * k); c.height = Math.round(ch * k);
            const cx = c.getContext("2d", { willReadFrequently: true }); cx.imageSmoothingQuality = "high"; cx.drawImage(bmp, x0, y0, cw, ch, 0, 0, c.width, c.height);
            const id = cx.getImageData(0, 0, c.width, c.height), st = stretch(id);
            for (const im of [id, st]) for (const b of BINARIZERS) { const r = await zxRead(im, b); if (r) return r.text; }
        }
        // 3) Bütün fotoğraf, diğer eşikleme yöntemleri
        for (const b of ["FixedThreshold", "GlobalHistogram"]) { const r = await zxRead(full, b); if (r) return r.text; }
        return null;
    }
    /* Çizgiler okunamazsa: barkodun altındaki rakamlar (OCR). Motor yalnızca gerektiğinde, bir kez yüklenir. */
    let ocrWorker = null;
    function loadScript(src) { return new Promise((ok, no) => { const s = document.createElement("script"); s.src = src; s.onload = ok; s.onerror = () => no(new Error("yüklenemedi")); document.head.appendChild(s); }); }
    async function getOcr() {
        if (ocrWorker) return ocrWorker;
        if (!window.Tesseract) await loadScript("/lib/tesseract/tesseract.min.js");
        ocrWorker = await Tesseract.createWorker("eng", 1, {
            workerPath: "/lib/tesseract/worker.min.js", corePath: "/lib/tesseract/core", langPath: "/lib/tesseract/lang", gzip: true,
        });
        await ocrWorker.setParameters({ tessedit_char_whitelist: "0123456789 " });
        return ocrWorker;
    }
    /** Fotoğrafta barkodun yerini bulur: dikey çizgi yoğunluğunun en fazla olduğu bölge. */
    function locateBarcode(src) {
        const W = src.width, H = src.height, k = Math.min(1, 720 / Math.max(W, H)), w = Math.round(W * k), h = Math.round(H * k);
        const c = document.createElement("canvas"); c.width = w; c.height = h;
        const x = c.getContext("2d", { willReadFrequently: true }); x.drawImage(src, 0, 0, w, h);
        const d = x.getImageData(0, 0, w, h).data, g = new Float32Array(w * h);
        for (let i = 0; i < w * h; i++) g[i] = d[i * 4] * 0.3 + d[i * 4 + 1] * 0.59 + d[i * 4 + 2] * 0.11;
        const B = 8, bw = Math.floor(w / B), bh = Math.floor(h / B), found = [];
        if (bw < 3 || bh < 3) return null;
        for (const vertical of [false, true]) {
            const m = new Float32Array(bw * bh);
            for (let y = 1; y < h - 1; y++) for (let xx = 1; xx < w - 1; xx++) {
                const i = y * w + xx, gx = Math.abs(g[i + 1] - g[i - 1]), gy = Math.abs(g[i + w] - g[i - w]);
                const s = vertical ? gy - gx : gx - gy; if (s <= 0) continue;
                const bx = (xx / B) | 0, by = (y / B) | 0; if (bx < bw && by < bh) m[by * bw + bx] += s;
            }
            const [rx, ry] = vertical ? [1, 2] : [2, 1];
            let best = -1, bi = 0;
            for (let by = 0; by < bh; by++) for (let bx = 0; bx < bw; bx++) {
                let s = 0;
                for (let dy = -ry; dy <= ry; dy++) for (let dx = -rx; dx <= rx; dx++) { const yy = by + dy, xx = bx + dx; if (yy >= 0 && yy < bh && xx >= 0 && xx < bw) s += m[yy * bw + xx]; }
                if (s > best) { best = s; bi = by * bw + bx; }
            }
            const thr = m[bi] * 0.3, seen = new Uint8Array(bw * bh), st = [bi]; seen[bi] = 1;
            let x0 = bw, x1 = 0, y0 = bh, y1 = 0;
            while (st.length) {
                const i = st.pop(), bx = i % bw, by = (i / bw) | 0;
                x0 = Math.min(x0, bx); x1 = Math.max(x1, bx); y0 = Math.min(y0, by); y1 = Math.max(y1, by);
                for (const [dx, dy] of [[1, 0], [-1, 0], [0, 1], [0, -1]]) {
                    const xx = bx + dx, yy = by + dy, j = yy * bw + xx;
                    if (xx >= 0 && xx < bw && yy >= 0 && yy < bh && !seen[j] && m[j] > thr) { seen[j] = 1; st.push(j); }
                }
            }
            found.push({ vertical, score: best, x: x0 * B / k, y: y0 * B / k, w: (x1 - x0 + 1) * B / k, h: (y1 - y0 + 1) * B / k });
        }
        return found.sort((a, b) => b.score - a.score)[0];
    }
    function rotated(src, deg) {
        const c = document.createElement("canvas"), q = deg % 180 !== 0;
        c.width = q ? src.height : src.width; c.height = q ? src.width : src.height;
        const x = c.getContext("2d"); x.translate(c.width / 2, c.height / 2); x.rotate(deg * Math.PI / 180); x.drawImage(src, -src.width / 2, -src.height / 2);
        return c;
    }
    /** OCR çıktısından EAN-13 / UPC-A numarası. Rakamların arasına karışan koruma çizgileri yalnızca
     *  barkod düzeninde bulunabilecekleri yerlerden atılır, sonuç kontrol hanesiyle doğrulanır.
     *  Çizgi "1" okunduysa güçlü, başka bir rakam okunduysa zayıf aday sayılır (teyit gerekir). */
    function findGtin(text) {
        const LAYOUT = { 13: [1, 7, 13], 12: [1, 6, 11, 12] }; // koruma çizgisinin girebileceği yerler
        let best = null, bestScore = 99, many = false;
        for (const line of text.split(/\n+/)) {
            const D = line.replace(/[^0-9]/g, "");
            if (D.length < 12 || D.length > 17) continue;
            for (const L of [13, 12]) {
                const slots = LAYOUT[L];
                for (let start = 0; start + L <= D.length; start++) {
                    for (let mask = 0; mask < (1 << slots.length); mask++) {
                        const extra = slots.filter((_, i) => mask & (1 << i));
                        if (start + L + extra.length > D.length) continue;
                        let code = "", p = start, weak = 0;
                        for (let i = 0; i <= L; i++) {
                            if (extra.includes(i)) { if (D[p] !== "1") weak++; p++; }
                            if (i < L) code += D[p++];
                        }
                        if (code.length !== L || !gtinOk(code)) continue;
                        // En az artık rakam bırakan, en az "zayıf" çizgi varsayan aday seçilir
                        const score = (D.length - (L + extra.length)) * 2 + weak + (L === 12 ? 0.5 : 0);
                        const val = L === 12 ? "0" + code : code;
                        if (score < bestScore - 1e-9) { best = { code: val, weak: weak > 0 }; bestScore = score; many = false; }
                        else if (Math.abs(score - bestScore) < 1e-9 && val !== best.code) many = true;
                    }
                }
            }
        }
        return many ? null : best; // aynı ölçüde iki farklı numara: emin değiliz
    }
    async function decodeDigits(bmp) {
        let src = bmp, box = locateBarcode(src);
        if (!box) return null;
        if (box.vertical) { src = rotated(bmp, 90); box = locateBarcode(src); if (!box) return null; }
        const w = await getOcr();
        const seen = new Map();
        // Rakam satırı çoğunlukla çizgilerin altında; bulunamazsa fotoğraf ters çekilmiş olabilir (180°)
        for (const flip of [0, 180]) {
            const s = flip ? rotated(src, 180) : src;
            const b = flip ? { ...box, x: s.width - box.x - box.w, y: s.height - box.y - box.h } : box;
            let digitsSeen = false;
            // Çizgi boyu her üründe farklı: birkaç yükseklikten kırpılır
            for (const [top, hh] of [[0.7, 0.55], [0.55, 0.45], [0.82, 0.5], [0.45, 0.35]]) {
                const cx = b.x - b.w * 0.12, cy = b.y + b.h * top, cw = b.w * 1.24, ch = b.h * hh;
                const k = Math.min(110 / ch, 1400 / cw), c = document.createElement("canvas");
                c.width = Math.max(1, Math.round(cw * k)); c.height = Math.max(1, Math.round(ch * k));
                const x = c.getContext("2d"); x.fillStyle = "#fff"; x.fillRect(0, 0, c.width, c.height);
                x.imageSmoothingQuality = "high"; x.drawImage(s, cx, cy, cw, ch, 0, 0, c.width, c.height);
                for (const psm of ["7", "6"]) {
                    await w.setParameters({ tessedit_pageseg_mode: psm });
                    const { data } = await w.recognize(c);
                    const text = data.text || "";
                    const many = text.split(/\n+/).some((l) => l.replace(/[^0-9]/g, "").length >= 8);
                    digitsSeen ||= many;
                    const hit = findGtin(text);
                    if (hit) {
                        const e = seen.get(hit.code) || { n: 0, strong: false };
                        e.n++; e.strong ||= !hit.weak; seen.set(hit.code, e);
                        if (e.n >= 2) return hit.code; // iki okumada aynı numara: güvenilir
                    }
                    if (!many) break; // bu kırpımda rakam satırı yok: ikinci yöntemle uğraşma
                }
            }
            if (digitsSeen) break; // rakamlar bu yönde vardı: ters çevirmeye gerek yok
        }
        // Tek okuma: yalnızca çelişen başka numara yoksa ve koruma çizgileri net okunduysa kabul edilir
        if (seen.size === 1) { const [code, e] = [...seen.entries()][0]; if (e.strong) return code; }
        return null;
    }
    async function decodeImage(file) {
        const bmp = await createImageBitmap(file, { imageOrientation: "from-image" }).catch(() => createImageBitmap(file));
        const code = await decodeBarcodeLines(bmp);
        if (code) return { code };
        photoLabel("Rakamlar okunuyor…");
        try { const d = await decodeDigits(bmp); if (d) return { code: d, ocr: true }; } catch { /* OCR yüklenemedi */ }
        return null;
    }
    photoInput?.addEventListener("change", async () => {
        const file = photoInput.files?.[0];
        photoInput.value = "";
        if (!file) return;
        if (running) await stopCamera();
        photoBtn.classList.add("is-busy");
        photoLabel("Okunuyor…");
        try {
            const r = await decodeImage(file);
            if (r) {
                if (r.ocr) vpToast("Barkod çizgileri net değildi; numara altındaki rakamlardan okundu: " + r.code + ". Ürünün doğru olduğunu kontrol edin.", "ok");
                lookup({ barcode: r.code });
            }
            else { beep(false); vpToast("Fotoğrafta barkod bulunamadı. Barkoda yaklaşıp netleşmesini bekleyin, rakamlar da görünecek şekilde yeniden çekin.", "err"); }
        } catch (e) { beep(false); vpToast("Fotoğraf okunamadı: " + (e?.message || e), "err"); }
        finally { photoBtn.classList.remove("is-busy"); photoLabel("Fotoğraf seçerek okut"); }
    });
    result.addEventListener("click", (e) => { if (e.target.closest("[data-next]")) scanAgain(); });
    document.addEventListener("visibilitychange", () => { if (document.hidden && running) stopCamera(); });
    toLoc?.addEventListener("change", () => { if (current) renderProduct(current); });

    /* Stok sayfasından gelen #urun=ID */
    const m = location.hash.match(/urun=(\d+)/);
    if (m) { lookup({ id: m[1] }, { auto: false }); history.replaceState(null, "", location.pathname + location.search); }
    else if (!("ontouchstart" in window)) manualInput.focus();
})();
