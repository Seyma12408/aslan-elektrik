/* =====================================================================
   Aslaneroğlu Elektrik — yıldırım efektleri
   - Açılış: karanlık → kıvılcımlar → yıldırım çakar → logo belirir → sayfa açılır
   - Banner ve koyu bölümlerde ara sıra çakan şimşekler
   ===================================================================== */
(function () {
  'use strict';
  var reduceMotion = window.matchMedia && matchMedia('(prefers-reduced-motion: reduce)').matches;
  var DPR = Math.min(window.devicePixelRatio || 1, 2);
  var rand = function (a, b) { return a + Math.random() * (b - a); };

  /* ---------- Şimşek geometrisi (orta nokta kaydırma) ---------- */
  function boltPath(x1, y1, x2, y2, roughness, minSeg) {
    var pts = [[x1, y1], [x2, y2]];
    var disp = Math.hypot(x2 - x1, y2 - y1) * roughness;
    while (disp > minSeg) {
      var next = [pts[0]];
      for (var i = 0; i < pts.length - 1; i++) {
        var a = pts[i], b = pts[i + 1];
        var mx = (a[0] + b[0]) / 2, my = (a[1] + b[1]) / 2;
        var dx = b[0] - a[0], dy = b[1] - a[1], len = Math.hypot(dx, dy) || 1;
        var off = rand(-disp, disp);
        next.push([mx - dy / len * off, my + dx / len * off], b);
      }
      pts = next;
      disp /= 2;
    }
    return pts;
  }

  /** Ana kol + dallar */
  function makeBolt(x1, y1, x2, y2, opts) {
    opts = opts || {};
    var main = boltPath(x1, y1, x2, y2, opts.rough || 0.22, opts.minSeg || 2.5);
    var branches = [];
    var count = opts.branches == null ? 4 : opts.branches;
    for (var i = 0; i < count; i++) {
      var idx = Math.floor(rand(0.15, 0.8) * main.length);
      var p = main[idx];
      var angle = Math.atan2(y2 - y1, x2 - x1) + rand(-0.9, 0.9);
      var len = Math.hypot(x2 - x1, y2 - y1) * rand(0.12, 0.35);
      var bp = boltPath(p[0], p[1], p[0] + Math.cos(angle) * len, p[1] + Math.sin(angle) * len, 0.3, 2);
      branches.push(bp);
    }
    return { main: main, branches: branches, born: performance.now(), life: opts.life || 520, width: opts.width || 2.2 };
  }

  function strokePath(ctx, pts) {
    ctx.beginPath();
    ctx.moveTo(pts[0][0], pts[0][1]);
    for (var i = 1; i < pts.length; i++) ctx.lineTo(pts[i][0], pts[i][1]);
    ctx.stroke();
  }

  function drawBolt(ctx, b, now, progress) {
    var age = now - b.born;
    var t = age / b.life;
    if (t >= 1) return false;
    // titreşimli sönüm
    var flicker = t < 0.15 ? 1 : (Math.random() < 0.25 ? 0.25 : 1) * (1 - t);
    var main = b.main;
    if (progress != null && progress < 1) main = main.slice(0, Math.max(2, Math.floor(main.length * progress)));
    ctx.save();
    ctx.lineJoin = 'round';
    ctx.lineCap = 'round';
    ctx.globalCompositeOperation = 'lighter';
    // dış parıltı
    ctx.shadowColor = 'rgba(90,160,255,1)';
    ctx.shadowBlur = 28 * DPR;
    ctx.strokeStyle = 'rgba(70,140,255,' + (0.55 * flicker) + ')';
    ctx.lineWidth = b.width * 4 * DPR;
    strokePath(ctx, main);
    // orta
    ctx.shadowBlur = 12 * DPR;
    ctx.strokeStyle = 'rgba(160,205,255,' + (0.9 * flicker) + ')';
    ctx.lineWidth = b.width * 1.6 * DPR;
    strokePath(ctx, main);
    // çekirdek
    ctx.shadowBlur = 0;
    ctx.strokeStyle = 'rgba(255,255,255,' + flicker + ')';
    ctx.lineWidth = b.width * 0.7 * DPR;
    strokePath(ctx, main);
    if (progress == null || progress >= 1) {
      ctx.shadowColor = 'rgba(90,160,255,1)';
      ctx.shadowBlur = 14 * DPR;
      ctx.strokeStyle = 'rgba(150,200,255,' + (0.6 * flicker) + ')';
      ctx.lineWidth = b.width * 0.8 * DPR;
      b.branches.forEach(function (bp) { strokePath(ctx, bp); });
    }
    ctx.restore();
    return true;
  }

  function fitCanvas(c) {
    var r = c.getBoundingClientRect();
    var w = Math.max(1, Math.round(r.width * DPR)), h = Math.max(1, Math.round(r.height * DPR));
    if (c.width !== w || c.height !== h) { c.width = w; c.height = h; }
    return { w: w, h: h };
  }

  /* ---------- Kıvılcım parçacıkları ---------- */
  function sparks(x, y, n, speed) {
    var arr = [];
    for (var i = 0; i < n; i++) {
      var a = rand(0, Math.PI * 2), v = rand(0.3, 1) * speed;
      arr.push({ x: x, y: y, vx: Math.cos(a) * v, vy: Math.sin(a) * v - speed * 0.2, life: rand(400, 1100), born: performance.now(), gold: Math.random() < 0.45 });
    }
    return arr;
  }
  function drawSparks(ctx, list, now) {
    ctx.save();
    ctx.globalCompositeOperation = 'lighter';
    for (var i = list.length - 1; i >= 0; i--) {
      var p = list[i], t = (now - p.born) / p.life;
      if (t >= 1) { list.splice(i, 1); continue; }
      p.x += p.vx; p.y += p.vy; p.vy += 0.12 * DPR; p.vx *= 0.985;
      ctx.strokeStyle = p.gold ? 'rgba(255,200,60,' + (1 - t) + ')' : 'rgba(150,205,255,' + (1 - t) + ')';
      ctx.lineWidth = 1.6 * DPR;
      ctx.beginPath(); ctx.moveTo(p.x, p.y); ctx.lineTo(p.x - p.vx * 2.5, p.y - p.vy * 2.5); ctx.stroke();
    }
    ctx.restore();
  }

  /* =====================================================================
     AÇILIŞ ANİMASYONU
     ===================================================================== */
  function runIntro() {
    var root = document.documentElement;
    var el = document.getElementById('aeIntro');
    if (!el) return;
    if (!root.classList.contains('ae-intro-on')) { el.remove(); return; }

    var canvas = document.getElementById('aeIntroCanvas');
    var ctx = canvas.getContext('2d');
    var size = fitCanvas(canvas);
    var bolts = [], parts = [], arcs = [];
    var timers = [];
    var done = false, mainBolt = null, strikeAt = 0;
    var logoBox = el.querySelector('.ae-intro__logo');

    function center() {
      var r = logoBox.getBoundingClientRect();
      var c = canvas.getBoundingClientRect();
      return { x: (r.left + r.width / 2 - c.left) * DPR, y: (r.top + r.height / 2 - c.top) * DPR, r: r.width / 2 * DPR };
    }
    function later(fn, ms) { timers.push(setTimeout(fn, ms)); }

    function frame(now) {
      if (done) return;
      size = fitCanvas(canvas);
      // iz bırakan sönüm
      ctx.globalCompositeOperation = 'source-over';
      ctx.fillStyle = 'rgba(0,0,0,0.35)';
      ctx.fillRect(0, 0, size.w, size.h);
      bolts = bolts.filter(function (b) {
        var prog = b === mainBolt ? Math.min(1, (now - strikeAt) / 140) : null;
        return drawBolt(ctx, b, now, prog);
      });
      arcs = arcs.filter(function (b) { return drawBolt(ctx, b, now); });
      drawSparks(ctx, parts, now);
      requestAnimationFrame(frame);
    }
    requestAnimationFrame(frame);

    // 1) Uzakta küçük çakmalar
    later(function () {
      bolts.push(makeBolt(rand(0.1, 0.35) * size.w, 0, rand(0.15, 0.3) * size.w, rand(0.25, 0.4) * size.h, { width: 1, branches: 2, life: 260 }));
    }, 180);
    later(function () {
      bolts.push(makeBolt(rand(0.7, 0.9) * size.w, 0, rand(0.7, 0.85) * size.w, rand(0.2, 0.35) * size.h, { width: 1, branches: 1, life: 220 }));
    }, 420);

    // 2) Ana yıldırım: tepeden logonun merkezine
    later(function () {
      var c = center();
      strikeAt = performance.now();
      mainBolt = makeBolt(c.x + rand(-0.12, 0.12) * size.w, -10, c.x, c.y, { width: 3.4, branches: 6, life: 900, rough: 0.2 });
      mainBolt.born = strikeAt;
      bolts.push(mainBolt);
      // yan kollar
      bolts.push(makeBolt(c.x, c.y, c.x + rand(-0.4, -0.2) * size.w, c.y + rand(0.1, 0.3) * size.h, { width: 1.4, branches: 2, life: 500 }));
      bolts.push(makeBolt(c.x, c.y, c.x + rand(0.2, 0.4) * size.w, c.y + rand(0.05, 0.25) * size.h, { width: 1.4, branches: 2, life: 500 }));
      el.classList.add('is-strike');
    }, 650);

    // 3) Çarpma: logo belirir, şok dalgası, kıvılcımlar
    later(function () {
      var c = center();
      el.classList.add('is-logo');
      parts = parts.concat(sparks(c.x, c.y, 90, 9 * DPR));
    }, 790);

    // 4) Firma adı
    later(function () { el.classList.add('is-name'); }, 1250);

    // 5) Logonun çevresinde elektrik arkları
    var arcTimer = setInterval(function () {
      if (!el.classList.contains('is-logo')) return;
      var c = center();
      var a1 = rand(0, Math.PI * 2), a2 = a1 + rand(0.5, 1.4);
      var r = c.r * 1.04;
      arcs.push(makeBolt(c.x + Math.cos(a1) * r, c.y + Math.sin(a1) * r, c.x + Math.cos(a2) * r, c.y + Math.sin(a2) * r,
        { width: 1.1, branches: 1, life: 240, rough: 0.35 }));
      if (Math.random() < 0.35) parts = parts.concat(sparks(c.x + Math.cos(a1) * r, c.y + Math.sin(a1) * r, 8, 4 * DPR));
    }, 140);
    timers.push(arcTimer);

    // 6) İkinci, daha küçük bir çakma (gök gürültüsü hissi)
    later(function () {
      var c = center();
      bolts.push(makeBolt(rand(0.6, 0.95) * size.w, -10, c.x + c.r * 0.8, c.y - c.r * 0.5, { width: 1.8, branches: 3, life: 380 }));
    }, 1900);

    // 7) Çıkış
    function finish() {
      if (done) return;
      clearInterval(arcTimer);
      timers.forEach(clearTimeout);
      el.classList.add('is-out');
      try { sessionStorage.setItem('ae-intro', '1'); } catch (e) { }
      setTimeout(function () {
        done = true;
        root.classList.remove('ae-intro-on');
        el.remove();
        window.dispatchEvent(new Event('resize')); // owl/wow yeniden ölçsün
      }, 900);
    }
    later(finish, 2900);
    document.getElementById('aeIntroSkip').addEventListener('click', finish);
    el.addEventListener('click', finish);
    window.addEventListener('keydown', function onKey() { finish(); window.removeEventListener('keydown', onKey); });
  }

  /* =====================================================================
     Arka plan şimşekleri (banner, çağrı bandı, koyu bölümler)
     ===================================================================== */
  function ambient(canvas, opts) {
    if (!canvas || reduceMotion) return;
    var ctx = canvas.getContext('2d');
    var bolts = [], parts = [], visible = false, running = false, nextAt = 0;
    opts = Object.assign({ minGap: 2600, maxGap: 6500, xFrom: 0.05, xTo: 0.95, yTo: [0.5, 0.95], width: 1.8, glow: true }, opts || {});

    function spawn(size) {
      var x1 = rand(opts.xFrom, opts.xTo) * size.w;
      var x2 = x1 + rand(-0.12, 0.12) * size.w;
      var y2 = rand(opts.yTo[0], opts.yTo[1]) * size.h;
      var b = makeBolt(x1, -5, x2, y2, { width: opts.width, branches: 3 + Math.floor(Math.random() * 3), life: rand(380, 650) });
      bolts.push(b);
      // çift çakma
      if (Math.random() < 0.45) setTimeout(function () { b.born = performance.now(); bolts.push(b); }, rand(90, 160));
      if (opts.glow) parts = parts.concat(sparks(x2, y2, 14, 4 * DPR));
      canvas.dispatchEvent(new CustomEvent('ae-strike'));
    }

    function frame(now) {
      if (!visible) { running = false; return; }
      var size = fitCanvas(canvas);
      ctx.clearRect(0, 0, size.w, size.h);
      if (now >= nextAt) {
        spawn(size);
        nextAt = now + rand(opts.minGap, opts.maxGap);
      }
      bolts = bolts.filter(function (b) { return drawBolt(ctx, b, now); });
      drawSparks(ctx, parts, now);
      requestAnimationFrame(frame);
    }

    var io = new IntersectionObserver(function (entries) {
      visible = entries[0].isIntersecting;
      if (visible && !running) {
        running = true;
        nextAt = performance.now() + (opts.firstDelay || rand(600, 1600));
        requestAnimationFrame(frame);
      }
    });
    io.observe(canvas);
  }

  function init() {
    runIntro();

    var hero = document.getElementById('aeHeroCanvas');
    if (hero) {
      var heroSection = hero.closest('.ae-hero');
      ambient(hero, { xFrom: 0.5, xTo: 0.97, minGap: 3200, maxGap: 7000, width: 2.2, firstDelay: 3600 });
      // çakma anında banner kısa bir an aydınlansın
      hero.addEventListener('ae-strike', function () {
        heroSection.classList.remove('ae-flash'); void heroSection.offsetWidth; heroSection.classList.add('ae-flash');
      });
    }
    document.querySelectorAll('.ae-cta__canvas').forEach(function (c) { ambient(c, { minGap: 3500, maxGap: 8000, width: 1.4 }); });
    document.querySelectorAll('.ae-page-header__canvas').forEach(function (c) { ambient(c, { xFrom: 0.45, minGap: 3000, maxGap: 7000, width: 1.6, firstDelay: 900 }); });
    document.querySelectorAll('.ae-why-canvas, .ae-mini-canvas').forEach(function (c) { ambient(c, { minGap: 2500, maxGap: 6000, width: 1.5, yTo: [0.3, 0.6] }); });
  }

  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', init);
  else init();
})();
