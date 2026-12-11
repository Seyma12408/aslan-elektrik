/* Aslaneroğlu Panel — genel davranışlar */
(function () {
    "use strict";
    const $ = (s, r = document) => r.querySelector(s);
    const $$ = (s, r = document) => Array.from(r.querySelectorAll(s));

    /* CSRF korumalı fetch */
    const csrf = () => $('meta[name="csrf"]')?.content || "";
    window.vpFetch = async (url, data, method = "POST") => {
        const res = await fetch(url, {
            method,
            headers: { "Content-Type": "application/json", "X-CSRF-TOKEN": csrf() },
            body: data === undefined ? undefined : JSON.stringify(data),
            credentials: "same-origin",
        });
        let body = null;
        try { body = await res.json(); } catch { /* boş yanıt */ }
        if (!res.ok) throw new Error(body?.error || "İşlem başarısız (" + res.status + ")");
        return body;
    };

    /* Kısa bildirim */
    window.vpToast = (msg, kind = "ok") => {
        const el = document.createElement("div");
        el.className = "flash vp-toast flash--" + kind;
        el.style.cssText = "position:fixed;right:20px;bottom:20px;z-index:100;max-width:420px;box-shadow:0 12px 30px rgba(0,0,0,.15)";
        el.textContent = msg;
        document.body.appendChild(el);
        setTimeout(() => { el.style.transition = "opacity .4s"; el.style.opacity = "0"; }, 2600);
        setTimeout(() => el.remove(), 3100);
    };

    /* Yan menü (mobil) */
    document.addEventListener("click", (e) => {
        if (e.target.closest("[data-side-open]")) document.body.classList.add("side-open");
        if (e.target.closest("[data-side-close]")) document.body.classList.remove("side-open");

        /* Açılır menüler */
        const ddBtn = e.target.closest("[data-dd]");
        $$(".vp-dd.is-open").forEach((d) => { if (!ddBtn || d !== ddBtn.parentElement) d.classList.remove("is-open"); });
        if (ddBtn) ddBtn.parentElement.classList.toggle("is-open");

        /* Bildirim kapatma */
        const dismiss = e.target.closest("[data-dismiss]");
        if (dismiss) dismiss.parentElement.remove();

        /* Diyalog aç/kapat */
        const opener = e.target.closest("[data-dialog]");
        if (opener) {
            e.preventDefault();
            const dlg = $(opener.dataset.dialog);
            if (dlg) {
                // data-fill-* ile form alanlarını doldur
                Object.entries(opener.dataset).forEach(([k, v]) => {
                    if (!k.startsWith("fill")) return;
                    const name = k.slice(4).replace(/^./, (c) => c.toLowerCase());
                    const input = dlg.querySelector(`[name="${name}"], [name="${name[0].toUpperCase() + name.slice(1)}"]`);
                    if (!input) return;
                    if (input.type === "checkbox") input.checked = v === "true";
                    else input.value = v;
                });
                dlg.showModal();
                dlg.querySelector("input:not([type=hidden]),select,textarea")?.focus();
            }
        }
        if (e.target.closest("[data-close]")) e.target.closest("dialog")?.close();
    });
    $$("dialog.modal").forEach((d) => d.addEventListener("click", (e) => { if (e.target === d) d.close(); }));

    /* Onay isteyen işlemler */
    document.addEventListener("submit", (e) => {
        const f = e.target;
        const msg = f.dataset.confirm || e.submitter?.dataset.confirm;
        if (msg && !confirm(msg)) { e.preventDefault(); return; }
        // çift gönderimi engelle
        if (f.dataset.sent && !f.hasAttribute("data-multi")) { e.preventDefault(); return; }
        if (f.method.toLowerCase() === "post") { f.dataset.sent = "1"; setTimeout(() => delete f.dataset.sent, 4000); }
    });
    document.addEventListener("click", (e) => {
        const a = e.target.closest("a[data-confirm]");
        if (a && !confirm(a.dataset.confirm)) e.preventDefault();
    });

    /* Seçince gönder */
    document.addEventListener("change", (e) => {
        if (e.target.matches("[data-autosubmit]")) e.target.form?.requestSubmit();
    });

    /* Bildirimler kendiliğinden kaybolsun */
    $$(".flash--ok").forEach((f) => setTimeout(() => { f.style.transition = "opacity .5s"; f.style.opacity = "0"; setTimeout(() => f.remove(), 500); }, 5000));

    /* Grafik ipuçları: [data-tip] öğeleri */
    $$(".chart").forEach((chart) => {
        let tip = null;
        chart.addEventListener("mousemove", (e) => {
            const t = e.target.closest("[data-tip]");
            if (!t) { tip?.remove(); tip = null; return; }
            if (!tip) { tip = document.createElement("div"); tip.className = "chart-tip"; chart.appendChild(tip); }
            const [title, value] = t.dataset.tip.split("|");
            tip.innerHTML = "";
            const b = document.createElement("b"); b.textContent = value || "";
            tip.append(title, b);
            const r = chart.getBoundingClientRect();
            tip.style.left = e.clientX - r.left + "px";
            tip.style.top = e.clientY - r.top - 8 + "px";
        });
        chart.addEventListener("mouseleave", () => { tip?.remove(); tip = null; });
    });

    /* İmza alanı */
    window.vpSignature = (canvas) => {
        const ctx = canvas.getContext("2d");
        let drawing = false, dirty = false, last = null;
        const fit = () => {
            const r = canvas.getBoundingClientRect();
            const dpr = window.devicePixelRatio || 1;
            canvas.width = r.width * dpr; canvas.height = r.height * dpr;
            ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
            ctx.lineWidth = 2.4; ctx.lineCap = "round"; ctx.lineJoin = "round"; ctx.strokeStyle = "#0b1526";
            dirty = false;
        };
        fit();
        const pos = (e) => { const r = canvas.getBoundingClientRect(); return { x: e.clientX - r.left, y: e.clientY - r.top }; };
        canvas.addEventListener("pointerdown", (e) => { drawing = true; last = pos(e); canvas.setPointerCapture(e.pointerId); });
        canvas.addEventListener("pointermove", (e) => {
            if (!drawing) return;
            const p = pos(e);
            ctx.beginPath(); ctx.moveTo(last.x, last.y); ctx.lineTo(p.x, p.y); ctx.stroke();
            last = p; dirty = true;
        });
        ["pointerup", "pointercancel", "pointerleave"].forEach((ev) => canvas.addEventListener(ev, () => { drawing = false; }));
        return {
            clear: fit,
            isEmpty: () => !dirty,
            toDataUrl: () => canvas.toDataURL("image/png"),
        };
    };
    $$("[data-signature]").forEach((form) => {
        const canvas = form.querySelector("canvas");
        const pad = window.vpSignature(canvas);
        form.querySelector("[data-sig-clear]")?.addEventListener("click", () => pad.clear());
        form.addEventListener("submit", (e) => {
            if (pad.isEmpty()) { e.preventDefault(); alert("Lütfen imza alanını doldurun."); delete form.dataset.sent; return; }
            form.querySelector("[name=dataUrl]").value = pad.toDataUrl();
        });
    });

    /* Ürün seçilince birim fiyatı doldur (malzeme ekleme vb.) */
    $$("[data-product-select]").forEach((sel) => {
        sel.addEventListener("change", () => {
            const opt = sel.selectedOptions[0];
            const target = sel.form?.querySelector(sel.dataset.productSelect);
            if (target && opt?.dataset.price) target.value = opt.dataset.price;
        });
    });
})();
