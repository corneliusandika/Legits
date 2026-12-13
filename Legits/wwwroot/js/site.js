// Legits: perilaku kecil di sisi browser. Semua halaman tetap berfungsi tanpa JS.
(() => {
  "use strict";
  const $ = (s, el = document) => el.querySelector(s);
  const $$ = (s, el = document) => [...el.querySelectorAll(s)];

  // ---------- toast ----------
  const toast = $("[data-toast]");
  if (toast) {
    const close = () => { toast.classList.add("is-leaving"); setTimeout(() => toast.remove(), 250); };
    $("[data-toast-close]", toast)?.addEventListener("click", close);
    setTimeout(close, toast.classList.contains("t-error") ? 8000 : 4500);
  }

  // ---------- menu akun: tutup saat klik di luar / Esc ----------
  $$("details.menu").forEach(d => {
    document.addEventListener("click", e => { if (d.open && !d.contains(e.target)) d.open = false; });
    d.addEventListener("keydown", e => { if (e.key === "Escape") { d.open = false; d.querySelector("summary").focus(); } });
  });

  // ---------- hitung mundur ----------
  // <time data-countdown="ISO" data-style="minutes" data-prefix="Tutup " data-suffix=" lagi">
  const fmt = (ms, style) => {
    const s = Math.floor(ms / 1000), d = Math.floor(s / 86400), h = Math.floor(s % 86400 / 3600),
          m = Math.floor(s % 3600 / 60), sec = s % 60;
    if (d > 0) return `${d} hari ${h} jam`;
    if (h > 0) return `${h} jam ${m} menit`;
    if (style === "minutes") return m > 0 ? `${m} menit` : "kurang dari semenit";
    return `${m} menit ${String(sec).padStart(2, "0")} detik`;
  };
  const timers = $$("[data-countdown]");
  if (timers.length) {
    const tick = () => {
      const now = Date.now();
      timers.forEach(t => {
        const left = new Date(t.dataset.countdown).getTime() - now;
        t.textContent = left <= 0
          ? (t.dataset.done ?? "Ditutup")
          : (t.dataset.prefix ?? "") + fmt(left, t.dataset.style) + (t.dataset.suffix ?? "");
        if (left <= 0 && !t.dataset.ended) {
          t.dataset.ended = "1";
          t.closest("[data-closes]")?.classList.add("is-closed");
          const btn = t.closest("[data-closes]")?.querySelector("[data-order-submit]");
          if (btn) { btn.disabled = true; btn.textContent = "PO sudah ditutup"; }
        }
      });
    };
    tick();
    setInterval(tick, 1000);
  }

  // ---------- konfirmasi aksi berbahaya ----------
  // <form data-confirm="Teks" data-confirm-title="Judul" data-confirm-ok="Label" data-confirm-safe>
  // data-confirm-safe: bukan tindakan merusak, jadi tombolnya tidak merah.
  const dlg = $("#confirm-dialog");
  $$('form[data-confirm]:not([data-confirm=""])').forEach(form => {
    form.addEventListener("submit", e => {
      if (form.dataset.confirmed === "1" || !dlg?.showModal) return;
      e.preventDefault();
      $("#confirm-title", dlg).textContent = form.dataset.confirmTitle || "Yakin?";
      $("#confirm-text", dlg).textContent = form.dataset.confirm;
      $("#confirm-ok", dlg).textContent = form.dataset.confirmOk || "Ya, lanjut";
      $("#confirm-ok", dlg).classList.toggle("btn-red", !("confirmSafe" in form.dataset));
      dlg.returnValue = "";
      dlg.showModal();
      dlg.addEventListener("close", () => {
        if (dlg.returnValue === "ok") { form.dataset.confirmed = "1"; form.requestSubmit(e.submitter); }
      }, { once: true });
    });
  });

  // ---------- lihat password & akun demo ----------
  $$("[data-peek]").forEach(btn => btn.addEventListener("click", () => {
    const input = document.getElementById(btn.dataset.peek);
    const show = input.type === "password";
    input.type = show ? "text" : "password";
    btn.setAttribute("aria-label", show ? "Sembunyikan password" : "Tampilkan password");
    btn.setAttribute("aria-pressed", show);
  }));

  // ---------- centang syarat password ----------
  $$("[data-rules]").forEach(list => {
    const input = document.getElementById(list.dataset.rules);
    const cek = () => $$("li", list).forEach(li => {
      const ok = new RegExp(li.dataset.test).test(input.value);
      li.classList.toggle("ok", ok);
      $(".sr", li).textContent = ok ? ": sudah" : ": belum";
    });
    input.addEventListener("input", cek);
    cek();
  });

  // ---------- stepper jumlah + total harga ----------
  $$("[data-stepper]").forEach(st => {
    const input = $("input", st);
    const min = +input.min || 1, max = +input.max || 10;
    const scope = st.closest("[data-order]");
    const price = +(scope?.dataset.price || 0);
    const total = scope?.querySelector("[data-total]");
    const dec = $("[data-dec]", st), inc = $("[data-inc]", st);
    const rp = n => "Rp" + n.toLocaleString("id-ID");
    const sync = () => {
      let v = Math.round(+input.value || min);
      v = Math.max(min, Math.min(max, v));
      input.value = v;
      dec.disabled = v <= min; inc.disabled = v >= max;
      if (total) total.textContent = rp(v * price);
    };
    dec.addEventListener("click", () => { input.value = +input.value - 1; sync(); });
    inc.addEventListener("click", () => { input.value = +input.value + 1; sync(); });
    input.addEventListener("change", sync);
    sync();
  });

  // ---------- pratinjau foto produk ----------
  $$("[data-photo-input]").forEach(input => {
    const preview = $(input.dataset.photoInput);
    const hint = $("[data-photo-hint]");
    input.addEventListener("change", () => {
      const f = input.files?.[0];
      if (!f || !preview) return;
      if (f.size > 2 * 1024 * 1024) {
        if (hint) { hint.textContent = "Ukuran foto maksimal 2 MB. Pilih foto lain."; hint.classList.add("field-error"); }
        input.value = "";
        return;
      }
      if (hint) { hint.textContent = f.name; hint.classList.remove("field-error"); }
      const img = new Image();
      img.alt = "Pratinjau foto";
      img.src = URL.createObjectURL(f);
      preview.replaceChildren(img);
      const rm = $("[name=RemovePhoto]");
      if (rm) rm.checked = false;
    });
  });

  // ---------- isi titik ambil dari pilihan cepat ----------
  $$("[data-fill]").forEach(b => b.addEventListener("click", () => {
    const target = $(b.dataset.target);
    if (target) { target.value = b.dataset.fill; target.focus(); }
    $$("[data-fill]").forEach(x => x.classList.toggle("on", x === b));
  }));

  // ---------- filter beranda: kirim otomatis saat select berubah ----------
  $$("[data-autosubmit]").forEach(el => el.addEventListener("change", () => el.form?.requestSubmit()));

  // ---------- kembali ke daftar menu dengan filter terakhir ----------
  $("[data-back]")?.addEventListener("click", e => {
    const from = document.referrer && new URL(document.referrer);
    if (from && from.origin === location.origin && from.pathname === "/menu") { e.preventDefault(); history.back(); }
  });

  // ---------- tombol "Pilih porsi" di HP hilang saat formulirnya terlihat ----------
  const jump = $("[data-jump]"), order = $("#pesan");
  if (jump && order && "IntersectionObserver" in window) {
    new IntersectionObserver(([x]) => {
      jump.classList.toggle("is-hidden", x.isIntersecting || x.boundingClientRect.top < 0);
    }, { threshold: .2 }).observe(order);
  }

  // ---------- sorot pesanan dari #order-123 ----------
  if (location.hash.startsWith("#order-")) {
    document.getElementById(location.hash.slice(1))?.classList.add("is-flash");
  }

  // ---------- favorit dan ikuti toko: kirim tanpa memuat ulang halaman ----------
  $$("form[data-toggle]").forEach(form => form.addEventListener("submit", async e => {
    e.preventDefault();
    const btn = $("button", form), on = $("[name=on]", form);
    if (form.dataset.busy) return;
    const turnOn = on.value === "true", label = $("[data-on]", btn);
    const show = v => {
      btn.setAttribute("aria-pressed", v);
      on.value = String(!v);
      if (label) label.textContent = v ? label.dataset.on : label.dataset.off;
    };
    const body = new FormData(form);
    form.dataset.busy = "1";
    show(turnOn);
    try {
      const r = await fetch(form.action, { method: "POST", body, headers: { "X-Requested-With": "XMLHttpRequest" } });
      if (r.status === 401) { location.href = "/akun/masuk?returnUrl=" + encodeURIComponent(location.pathname + location.search); return; }
      if (!r.ok) throw new Error(r.status);
      const n = form.closest(".shop-head")?.querySelector("[data-followers]");
      if (n) n.textContent = +n.textContent + (turnOn ? 1 : -1);
    } catch { show(!turnOn); }
    delete form.dataset.busy;
  }));


  // ---------- salin link menu ----------
  $$("[data-share]").forEach(b => b.addEventListener("click", async () => {
    const url = b.dataset.share;
    try {
      if (navigator.share) await navigator.share({ title: document.title, url });
      else { await navigator.clipboard.writeText(url); b.querySelector("span").textContent = "Link disalin"; }
    } catch { /* dibatalkan pengguna */ }
  }));

  // Hapus pesan error begitu isian diperbaiki, termasuk lewat tempel atau isi otomatis.
  // Kalau baru hilang saat tombol diklik, tombolnya bergeser dan kliknya meleset.
  document.addEventListener('input', (e) => {
    if (window.jQuery?.fn.valid && e.target.classList?.contains('input-validation-error')) window.jQuery(e.target).valid();
  });
})();
