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
    // iPhone/Safari ve masaüstü Chrome'da yerleşik barkod okuyucu yok: zxing (WebAssembly) ile aynı arayüz sağlanır.
    // Okuma motoru kendi sunucumuzdan yüklenir.
    if (window.BarcodeDetectionAPI?.setZXingModuleOverrides) {
        window.BarcodeDetectionAPI.setZXingModuleOverrides({
            locateFile: (path, prefix) => path.endsWith(".wasm") ? "/lib/barcode-detector/zxing_reader.wasm" : prefix + path,
        });
    }
    const app = $("#scanApp");
    if (!app) return;
    const locationId = +app.dataset.location;
    const jobId = app.dataset.job ? +app.dataset.job : null;
    const result = $("#result"), manualForm = $("#manualForm"), manualInput = $("#manualInput");
    const camBtn = $("#camBtn"), camNote = $("#camNote"), readerEl = $("#reader"), tpl = $("#tplProduct");
    const quick = $("#quick"), quickBox = $("#quickBox"), toBox = $("#toBox"), toLoc = $("#toLoc"), hint = $("#modeHint");
    const MODES = ["cikis", "giris", "aktar", "sayim"];
    let mode = jobId ? "is" : (MODES.includes(localStorage.getItem("ae-scan-mode")) ? localStorage.getItem("ae-scan-mode") : "cikis");

    const fmt = (n) => Number(n).toLocaleString("tr-TR", { maximumFractionDigits: 3 });
    const parseNum = (v) => { const s = String(v ?? "").replace(/\s/g, "").replace(",", "."); if (s === "") return null; const n = Number(s); return Number.isFinite(n) ? n : null; };
    const fmtInput = (n) => String(Math.round(n * 1000) / 1000).replace(".", ",");
    const LABEL = { giris: "Stoğa ekle (giriş)", cikis: "Stoktan düş (çıkış)", sayim: "Sayımı kaydet", aktar: "Aktar", is: "İşe ekle (stoktan düş)" };
    const DONE = { giris: "Stoğa eklendi", cikis: "Stoktan düşüldü", sayim: "Sayım kaydedildi", aktar: "Aktarıldı", is: "İşe eklendi" };
    const HINT = {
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
        quickBox.hidden = mode === "sayim";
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
            beep(true);
            renderProduct(p, done);
            if (auto && quick.checked && mode !== "sayim") move({ qty: 1 });
        } catch (e) {
            result.innerHTML = "";
            beep(false);
            vpToast("Bağlantı hatası: " + e.message, "err");
            resumeSoon(1500);
        }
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
              <label class="field span-6"><span>Kategori</span><select data-f="cat" class="input">${CATS.map((c) => `<option>${c}</option>`).join("")}</select></label>
              <label class="field span-6"><span>Birim</span><select data-f="unit" class="input"><option>adet</option><option>m</option><option>paket</option><option>kutu</option><option>top</option><option>kg</option></select></label>
              <label class="field span-6"><span>Elimizdeki miktar</span><input data-f="qty" class="input" inputmode="decimal" placeholder="ör. 10"></label>
              <label class="field span-6"><span>Satış fiyatı ₺</span><input data-f="price" class="input" inputmode="decimal" placeholder="isteğe bağlı"></label>
              <button class="btn btn--primary" type="button" data-create style="height:50px"><i class="fas fa-save"></i> Ürünü kaydet ve stoğa ekle</button>
              <button class="btn" type="button" data-next>Vazgeç</button>
            </div>`;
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
                const r = await vpFetch("/depo/api/urun", { barcode, name, unit, category: card.querySelector("[data-f=cat]").value, sellPrice: price, initialQty: initial, locationId });
                beep(true);
                const msg = initial > 0 ? `Ürün kaydedildi · ${fmt(initial)} ${unit} stoğa eklendi` : "Ürün kaydedildi";
                vpToast(msg);
                lookup({ id: r.id }, { auto: false, done: { ok: true, text: msg } });
            } catch (e) { vpToast(e.message, "err"); btn.disabled = false; }
        };
        card.querySelector("[data-create]").addEventListener("click", save);
        card.querySelectorAll("input").forEach((i) => i.addEventListener("keydown", (e) => { if (e.key === "Enter") { e.preventDefault(); save(); } }));
    }

    function renderProduct(p, done = null) {
        current = p;
        const node = tpl.content.cloneNode(true);
        const f = (n) => node.querySelector(`[data-f="${n}"]`);
        f("name").textContent = p.name;
        f("meta").textContent = [p.barcode, p.brand, p.category, p.shelf ? "Raf " + p.shelf : null].filter(Boolean).join(" · ");
        f("here").textContent = `${fmt(p.here)} ${p.unit}`;
        f("total").textContent = `${fmt(p.total)} ${p.unit}`;
        if (p.here <= 0) f("here").classList.add("bad");
        if (p.lowTotal) f("total").classList.add("bad");

        const warns = [];
        if (p.here < 0) warns.push("Bu yerde stok eksiye düşmüş. Sayım yapılması önerilir.");
        if (p.lowTotal) warns.push(`Tüm stok kritik seviyede (en az ${fmt(p.minStock)} ${p.unit} olmalı). Sipariş listesine düştü.`);
        else if (p.lowHere) warns.push("Bu yerdeki stok kritik seviyenin altında.");
        if (warns.length) { f("warn").hidden = false; f("warn").textContent = "⚠️ " + warns.join(" "); }

        const others = (p.levels || []).filter((l) => l.id !== locationId);
        if (others.length) f("levels").textContent = "Diğer yerlerde: " + others.map((l) => `${l.name} ${fmt(l.qty)}`).join(" · ");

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

        result.replaceChildren(node);
        const qty = result.querySelector("[data-f=qty]");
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
        lookup({ barcode: code });
    });
    let buf = "", lastKey = 0;
    document.addEventListener("keydown", (e) => {
        if (e.target.matches?.("input, textarea, select")) return;
        const now = performance.now();
        if (now - lastKey > 60) buf = "";
        lastKey = now;
        if (e.key === "Enter" && buf.length >= 4) { e.preventDefault(); lookup({ barcode: buf }); buf = ""; }
        else if (e.key.length === 1) buf += e.key;
    });

    /* ---------- Kamera ----------
     * Kamera görüntüsünden saniyede ~7 kare alınıp BarcodeDetector'a verilir.
     * Android Chrome'da telefonun kendi okuyucusu, iPhone / masaüstü / Firefox'ta zxing (WebAssembly) kullanılır.
     */
    const DET_FORMATS = ["ean_13", "ean_8", "upc_a", "upc_e", "code_128", "code_39", "code_93", "itf", "codabar", "qr_code", "data_matrix"];
    let detector = null;
    async function getDetector() {
        if (detector) return detector;
        if (!("BarcodeDetector" in window)) return null;
        let formats = DET_FORMATS;
        try { const sup = await BarcodeDetector.getSupportedFormats(); formats = DET_FORMATS.filter((f) => sup.includes(f)); } catch { /* */ }
        detector = new BarcodeDetector({ formats: formats.length ? formats : DET_FORMATS });
        return detector;
    }
    let stream = null, video = null, running = false, paused = false, lastCode = "", lastSeen = 0, resumeTimer = 0, loopTimer = 0, torchOn = false, scanning = false;
    const frame = document.createElement("canvas");
    const torchBtn = $("#torchBtn");
    function setCam(on) {
        camBtn.querySelector("span").textContent = on ? "Kamerayı kapat" : "Kamerayla okut"; camBtn.classList.toggle("is-on", on);
        if (!on && torchBtn) { torchBtn.hidden = true; torchOn = false; torchBtn.classList.remove("is-on"); }
    }
    function camError(text) { readerEl.hidden = true; camNote.hidden = false; camNote.textContent = text; }
    async function startCamera() {
        if (!window.isSecureContext || !navigator.mediaDevices?.getUserMedia) { camError("Kamera yalnızca https bağlantıda çalışır. Barkodu elle yazabilir veya “Fotoğraf seçerek okut” düğmesini kullanabilirsiniz."); return; }
        const det = await getDetector().catch(() => null);
        if (!det) { camError("Bu tarayıcıda canlı okuma desteklenmiyor. “Fotoğraf seçerek okut” düğmesini kullanın."); return; }
        try {
            stream = await navigator.mediaDevices.getUserMedia({ audio: false, video: { facingMode: { ideal: "environment" }, width: { ideal: 1920 }, height: { ideal: 1080 } } });
        } catch (err) {
            camError(err?.name === "NotAllowedError"
                ? "Kamera izni verilmedi. Tarayıcı / telefon ayarlarından bu siteye kamera izni verip sayfayı yenileyin."
                : "Kamera açılamadı (" + (err?.message || err) + "). “Fotoğraf seçerek okut” düğmesini deneyin.");
            return;
        }
        const track = stream.getVideoTracks()[0];
        try { await track.applyConstraints({ advanced: [{ focusMode: "continuous" }] }); } catch { /* desteklenmiyor */ }
        video = document.createElement("video");
        video.setAttribute("playsinline", ""); video.setAttribute("autoplay", ""); video.muted = true;
        video.srcObject = stream;
        const guide = document.createElement("div"); guide.className = "scan-guide";
        readerEl.replaceChildren(video, guide);
        readerEl.hidden = false; camNote.hidden = true;
        try { await video.play(); } catch { /* iOS: autoplay ile oynar */ }
        running = true; paused = false; setCam(true);
        // Fener (flaş) desteği
        try {
            if (torchBtn && track.getCapabilities?.().torch) {
                torchBtn.hidden = false;
                torchBtn.onclick = async () => { try { torchOn = !torchOn; await track.applyConstraints({ advanced: [{ torch: torchOn }] }); torchBtn.classList.toggle("is-on", torchOn); } catch { /* */ } };
            }
        } catch { /* */ }
        readerEl.scrollIntoView({ behavior: "smooth", block: "start" });
        loop();
    }
    async function loop() {
        if (!running) return;
        if (!paused && !busy && !scanning && video.readyState >= 2 && video.videoWidth) {
            scanning = true;
            try {
                // Kareyi en fazla 1280 piksel genişliğe indir (hız), barkod kırpılmasın diye tamamı taranır
                const k = Math.min(1, 1280 / video.videoWidth);
                frame.width = Math.round(video.videoWidth * k); frame.height = Math.round(video.videoHeight * k);
                frame.getContext("2d", { willReadFrequently: true }).drawImage(video, 0, 0, frame.width, frame.height);
                const found = await detector.detect(frame);
                const code = found.find((x) => x.rawValue)?.rawValue;
                if (code) onScan(code);
                // Barkod kameradan çekildi: aynı ürün yeniden okutulabilir (tutulduğu sürece tekrar sayılmaz)
                else if (lastCode && Date.now() - lastSeen > 700) lastCode = "";
            } catch { /* kare atlanır */ }
            scanning = false;
        }
        loopTimer = setTimeout(loop, 140);
    }
    async function stopCamera() {
        clearTimeout(resumeTimer); clearTimeout(loopTimer);
        stream?.getTracks().forEach((t) => t.stop());
        stream = null; running = false; paused = false; readerEl.hidden = true; readerEl.replaceChildren(); setCam(false);
    }
    function onScan(code) {
        const same = code === lastCode;
        lastSeen = Date.now();
        if (busy || paused || same) return;
        lastCode = code;
        paused = true;
        lookup({ barcode: code });
    }
    function resume() { clearTimeout(resumeTimer); if (running) paused = false; }
    /** Kamera açıksa, sonucu bir süre gösterdikten sonra okumaya devam eder (kart ekranda kalır). */
    function resumeSoon(ms) { if (running) { clearTimeout(resumeTimer); resumeTimer = setTimeout(resume, ms); } }
    function scanAgain() {
        result.innerHTML = ""; current = null; lastCode = "";
        if (running) { resume(); readerEl.scrollIntoView({ behavior: "smooth" }); }
        else manualInput.focus();
    }
    camBtn.addEventListener("click", () => (running ? stopCamera() : startCamera()));

    /* ---------- Fotoğraftan okuma: telefonun kendi kamerası odaklayıp çeker, en sağlam yol ---------- */
    const photoBtn = $("#photoBtn"), photoInput = $("#photoInput");
    async function decodeImage(file) {
        if ("BarcodeDetector" in window) {
            const bmp = await createImageBitmap(file);
            // Büyük fotoğrafı küçült (hız); küçük barkodlar için önce tam boyut denenir
            const det = await getDetector();
            const tryOn = async (src) => { const r = await det.detect(src); return r.find((x) => x.rawValue)?.rawValue || null; };
            let code = null;
            try { code = await tryOn(bmp); } catch { /* */ }
            if (!code && Math.max(bmp.width, bmp.height) > 1600) {
                const k = 1600 / Math.max(bmp.width, bmp.height), c = document.createElement("canvas");
                c.width = Math.round(bmp.width * k); c.height = Math.round(bmp.height * k);
                c.getContext("2d").drawImage(bmp, 0, 0, c.width, c.height);
                try { code = await tryOn(c); } catch { /* */ }
            }
            if (code) return code;
        }
        return null;
    }
    photoInput?.addEventListener("change", async () => {
        const file = photoInput.files?.[0];
        photoInput.value = "";
        if (!file) return;
        if (running) await stopCamera();
        photoBtn.classList.add("is-busy");
        photoBtn.querySelector("span").textContent = "Okunuyor…";
        try {
            const code = await decodeImage(file);
            if (code) lookup({ barcode: code });
            else { beep(false); vpToast("Fotoğrafta barkod bulunamadı. Barkodun net ve tamamen göründüğü bir fotoğraf seçin.", "err"); }
        } catch (e) { beep(false); vpToast("Fotoğraf okunamadı: " + (e?.message || e), "err"); }
        finally { photoBtn.classList.remove("is-busy"); photoBtn.querySelector("span").textContent = "Fotoğraf seçerek okut"; }
    });
    result.addEventListener("click", (e) => { if (e.target.closest("[data-next]")) scanAgain(); });
    document.addEventListener("visibilitychange", () => { if (document.hidden && running) stopCamera(); });
    toLoc?.addEventListener("change", () => { if (current) renderProduct(current); });

    /* Stok sayfasından gelen #urun=ID */
    const m = location.hash.match(/urun=(\d+)/);
    if (m) { lookup({ id: m[1] }, { auto: false }); history.replaceState(null, "", location.pathname + location.search); }
    else if (!("ontouchstart" in window)) manualInput.focus();
})();
