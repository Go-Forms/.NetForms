// Only an explicit language switch should override browser preferences.
for (const link of document.querySelectorAll('[data-lang-choice]')) {
  link.addEventListener('click', () => {
    try { localStorage.setItem('netforms-lang', link.dataset.langChoice); }
    catch { /* Navigation still works with storage disabled. */ }
  });
}

// Keep the full contents menu accessible without JavaScript.
if (window.matchMedia('(max-width: 52rem)').matches) {
  document.querySelector('.docs-nav details')?.removeAttribute('open');
}
