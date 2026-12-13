// Halaman depan: foto makanan bergerak parallax dan berputar pelan saat di-scroll, warna toko menyapu kartu jadwal,
// dan kata kunci di panel penutup menyala satu per satu saat di-scroll.
// Tanpa JS atau saat pengguna mengurangi gerak, semuanya langsung tampil dalam keadaan akhir.
(() => {
  "use strict";
  if (matchMedia("(prefers-reduced-motion: reduce)").matches) return;
  const hero = document.querySelector("[data-hero]");
  const cards = [...document.querySelectorAll("[data-card]")];
  const panel = document.querySelector("[data-panel]");
  if (!hero || !panel) return;
  const marks = [...panel.querySelectorAll("mark")];

  const clamp = v => Math.min(1, Math.max(0, v));
  const ease = v => 1 - Math.pow(1 - v, 3);        // cepat lalu mengendap
  const set = (el, v) => el.style.setProperty("--k", v.toFixed(3));

  let tops = [], area, vh, end, scroll = scrollY, running = false;

  // Catat posisi kartu dan panel dalam koordinat dokumen.
  function measure() {
    vh = innerHeight;
    end = document.documentElement.scrollHeight - vh;
    tops = cards.map(c => c.getBoundingClientRect().top + scrollY);
    area = panel.getBoundingClientRect().top + scrollY;
  }

  function draw() {
    scroll += (scrollY - scroll) * .2;             // halus, tidak patah-patah
    set(hero, scroll / vh);
    cards.forEach((c, i) => set(c, ease(clamp((scroll - tops[i] + .92 * vh) / (.3 * vh)))));

    const from = area - vh, to = Math.min(end, area - .12 * vh), t = (scroll - from) / (to - from);
    set(panel, ease(clamp(t / .6)));
    marks.forEach((m, i) => set(m, ease(clamp((t - .4 - i * .5 / marks.length) / .12))));

    running = Math.abs(scrollY - scroll) > .3;
    if (running) requestAnimationFrame(draw);
  }
  const wake = () => { if (!running) { running = true; requestAnimationFrame(draw); } };

  addEventListener("scroll", wake, { passive: true });
  new ResizeObserver(() => { measure(); wake(); }).observe(document.body);
})();
