/* Aslaneroğlu Saha & Depo — barkod ekranı
 * Telefon kamerası (html5-qrcode, destekleyen tarayıcıda yerleşik BarcodeDetector),
 * USB/Bluetooth okuyucu (klavye gibi yazar + Enter) ve elle giriş.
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
    let mode = jobId ? "is" : (localStorage.getItem("ae-scan-mode") || "cikis");

    const fmt = (n) => Number(n).toLocaleString("tr-TR", { maximumFractionDigits: 3 });
    const parseNum = (v) => { const n = Number(String(v).replace(/\s/g, "").replace(",", ".")); return Number.isFinite(n) ? n : null; };
    const fmtInput = (n) => String(Math.round(n * 1000) / 1000).replace(".", ",");
    const LABEL = { giris: "Giriş yap", cikis: "Çıkış yap", sayim: "Sayımı kaydet", is: "İşe ekle (stoktan düş)" };
    const DONE = { giris: "Giriş", cikis: "Çıkış", sayim: "Sayım", is: "İşe eklendi" };

    /* Mod seçimi */
    document.querySelectorAll("[data-mode]").forEach((b) => {
        b.classList.toggle("is-active", b.dataset.mode === mode);
        b.addEventListener("click", () => {
            mode = b.dataset.mode; localStorage.setItem("ae-scan-mode", mode);
            document.querySelectorAll("[data-mode]").forEach((x) => x.classList.toggle("is-active", x === b));
            if (current) renderProduct(current);
        });
    });

    /* Geri bildirim */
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

    /* Ürün sorgulama */
    let current = null;
    async function lookup({ barcode, id }) {
        barcode = (barcode || "").trim();
        if (!barcode && !id) return;
        result.innerHTML = '<div class="card"><div class="empty">Aranıyor…</div></div>';
        const qs = id ? `id=${encodeURIComponent(id)}` : `barkod=${encodeURIComponent(barcode)}`;
        try {
            const res = await fetch(`/depo/api/urun?${qs}&konum=${locationId}`, { credentials: "same-origin" });
            if (res.status === 401) { location.href = "/depo/giris?returnUrl=/depo/tara"; return; }
            if (res.status === 404) { beep(false); renderNotFound(barcode); return; }
            if (!res.ok) throw new Error("Sunucu hatası");
            beep(true);
            renderProduct(await res.json());
        } catch (e) {
            result.innerHTML = "";
            vpToast("Bağlantı hatası: " + e.message, "err");
        }
    }

    function renderNotFound(barcode) {
        current = null;
        result.innerHTML = "";
        const card = document.createElement("div");
        card.className = "pcard";
        card.innerHTML = `<h2>Bu barkod kayıtlı değil</h2><div class="pcard__meta mono"></div>
            <div class="form-grid">
              <label class="field"><span>Ürün adı</span><input data-f="name" class="input" maxlength="200" placeholder="ör. Viko 2'li priz"></label>
              <label class="field span-6"><span>Birim</span><input data-f="unit" class="input" value="adet" maxlength="20"></label>
              <label class="field span-6"><span>Satış ₺</span><input data-f="price" class="input" inputmode="decimal"></label>
              <button class="btn btn--primary" type="button" data-create style="height:48px">Ürünü kaydet</button>
              <button class="btn" type="button" data-next>Vazgeç</button>
            </div>`;
        card.querySelector(".pcard__meta").textContent = barcode;
        result.appendChild(card);
        card.querySelector("[data-f=name]").focus();
        card.querySelector("[data-create]").addEventListener("click", async () => {
            const name = card.querySelector("[data-f=name]").value.trim();
            if (name.length < 2) { vpToast("Ürün adını yazın", "err"); return; }
            try {
                const r = await vpFetch("/depo/api/urun", { barcode, name, unit: card.querySelector("[data-f=unit]").value, sellPrice: parseNum(card.querySelector("[data-f=price]").value) });
                vpToast("Ürün kaydedildi");
                lookup({ id: r.id });
            } catch (e) { vpToast(e.message, "err"); }
        });
    }

    function renderProduct(p) {
        current = p;
        const node = tpl.content.cloneNode(true);
        const f = (n) => node.querySelector(`[data-f="${n}"]`);
        f("name").textContent = p.name;
        f("meta").textContent = [p.barcode, p.brand, p.shelf ? "Raf " + p.shelf : null].filter(Boolean).join(" · ");
        f("here").textContent = `${fmt(p.here)} ${p.unit}`;
        f("total").textContent = `${fmt(p.total)} ${p.unit}`;
        if (p.here < 0) f("here").classList.add("bad");
        if (mode === "sayim") f("qty").value = fmtInput(Math.max(0, p.here));
        const go = node.querySelector("[data-go]");
        go.textContent = LABEL[mode];
        go.classList.add(mode === "is" ? "cikis" : mode);
        result.replaceChildren(node);
        const qty = result.querySelector("[data-f=qty]");
        result.querySelectorAll("[data-step]").forEach((b) => b.addEventListener("click", () => {
            qty.value = fmtInput(Math.max(0, (parseNum(qty.value) || 0) + Number(b.dataset.step)));
        }));
        result.querySelector("[data-go]").addEventListener("click", () => move());
        qty.addEventListener("keydown", (e) => { if (e.key === "Enter") { e.preventDefault(); move(); } });
        qty.select();
        result.scrollIntoView({ behavior: "smooth", block: "start" });
    }

    async function move(force = false) {
        if (!current) return;
        const qtyEl = result.querySelector("[data-f=qty]"), noteEl = result.querySelector("[data-f=note]");
        const qty = parseNum(qtyEl.value);
        if (qty === null || qty < 0 || (mode !== "sayim" && qty === 0)) { vpToast("Geçerli bir miktar girin", "err"); qtyEl.focus(); return; }
        if (mode === "sayim" && !confirm(`Bu konumdaki stok ${fmt(qty)} ${current.unit} olarak ayarlansın mı?`)) return;
        const btn = result.querySelector("[data-go]");
        btn.disabled = true;
        try {
            const res = await fetch("/depo/api/hareket", {
                method: "POST", credentials: "same-origin",
                headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": document.querySelector('meta[name="csrf"]').content },
                body: JSON.stringify({ productId: current.id, locationId, type: mode === "is" ? "cikis" : mode, qty, note: noteEl.value, force, jobId }),
            });
            const data = await res.json().catch(() => ({}));
            if (res.status === 409 && data.needsForce) {
                btn.disabled = false;
                if (confirm(`${data.error}\nYine de devam edilsin mi? (stok eksiye düşer)`)) return move(true);
                return;
            }
            if (!res.ok) throw new Error(data.error || "İşlem başarısız");
            beep(true);
            vpToast(`${DONE[mode]}: ${fmt(qty)} ${current.unit} · bu konumda kalan ${fmt(data.here)}`);
            addRecent(qty, data);
            current = data;
            if (running) scanAgain(); else renderProduct(data);
        } catch (e) {
            beep(false); vpToast(e.message, "err"); btn.disabled = false;
        }
    }

    function addRecent(qty, p) {
        const list = $("#recent");
        list.querySelector(".empty")?.remove();
        const li = document.createElement("li");
        li.className = mode === "giris" ? "in" : mode === "sayim" ? "cnt" : "out";
        const b = document.createElement("b"); b.textContent = (mode === "giris" ? "+" : mode === "sayim" ? "=" : "−") + fmt(qty);
        const d = document.createElement("div"); d.className = "list__main";
        const t = document.createElement("span"); t.className = "list__title"; t.textContent = p.name;
        const s = document.createElement("div"); s.className = "list__sub"; s.textContent = `şimdi · kalan ${fmt(p.here)} ${p.unit}`;
        d.append(t, s); li.append(b, d); list.prepend(li);
    }

    /* Elle giriş / USB okuyucu */
    manualForm.addEventListener("submit", (e) => {
        e.preventDefault();
        const code = manualInput.value.trim();
        if (!code) return;
        manualInput.value = "";
        lookup({ barcode: code });
    });
    let buf = "", lastKey = 0;
    document.addEventListener("keydown", (e) => {
        if (e.target.matches?.("input, textarea, select")) return;
        const now = performance.now();
        if (now - lastKey > 60) buf = "";
        lastKey = now;
        if (e.key === "Enter" && buf.length >= 4) { lookup({ barcode: buf }); buf = ""; }
        else if (e.key.length === 1) buf += e.key;
    });

    /* Kamera */
    let scanner = null, running = false, lastCode = "", lastAt = 0;
    function setCam(on) { camBtn.querySelector("span").textContent = on ? "Kamerayı kapat" : "Kamerayla okut"; }
    async function startCamera() {
        if (!window.isSecureContext) { camNote.hidden = false; camNote.textContent = "Kamera yalnızca https bağlantıda çalışır. Barkodu elle yazabilir veya USB okuyucu kullanabilirsiniz."; return; }
        if (!window.Html5Qrcode) { camNote.hidden = false; camNote.textContent = "Barkod kütüphanesi yüklenemedi, sayfayı yenileyin."; return; }
        const F = window.Html5QrcodeSupportedFormats;
        scanner = scanner || new window.Html5Qrcode("reader", {
            formatsToSupport: [F.EAN_13, F.EAN_8, F.UPC_A, F.UPC_E, F.CODE_128, F.CODE_39, F.CODE_93, F.ITF, F.CODABAR, F.QR_CODE, F.DATA_MATRIX],
            experimentalFeatures: { useBarCodeDetectorIfSupported: true }, verbose: false,
        });
        readerEl.hidden = false;
        try {
            await scanner.start({ facingMode: "environment" },
                { fps: 12, qrbox: (w, h) => ({ width: Math.floor(w * 0.85), height: Math.floor(Math.min(h * 0.5, w * 0.45)) }) },
                onScan, () => {});
            running = true; setCam(true); camNote.hidden = true;
        } catch (err) {
            readerEl.hidden = true; camNote.hidden = false;
            camNote.textContent = "Kamera açılamadı. Tarayıcıya kamera izni verin. (" + (err?.message || err) + ")";
        }
    }
    async function stopCamera() {
        if (scanner && running) { try { await scanner.stop(); } catch { /* */ } }
        running = false; readerEl.hidden = true; setCam(false);
    }
    function onScan(code) {
        const now = Date.now();
        if (code === lastCode && now - lastAt < 2500) return;
        lastCode = code; lastAt = now;
        try { scanner.pause(true); } catch { /* */ }
        lookup({ barcode: code });
    }
    function scanAgain() {
        result.innerHTML = ""; current = null; lastCode = "";
        if (scanner && running) { try { scanner.resume(); } catch { /* */ } readerEl.scrollIntoView({ behavior: "smooth" }); }
        else manualInput.focus();
    }
    camBtn.addEventListener("click", () => (running ? stopCamera() : startCamera()));
    result.addEventListener("click", (e) => { if (e.target.closest("[data-next]")) scanAgain(); });
    document.addEventListener("visibilitychange", () => { if (document.hidden && running) stopCamera(); });

    /* Stok sayfasından gelen #urun=ID */
    const m = location.hash.match(/urun=(\d+)/);
    if (m) { lookup({ id: m[1] }); history.replaceState(null, "", location.pathname + location.search); }
    else if (!("ontouchstart" in window)) manualInput.focus();
})();
