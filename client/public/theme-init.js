// Apply the saved theme before Angular boots so the page doesn't flash the wrong colors.
// A separate file (not an inline script) so the Content-Security-Policy can forbid inline scripts.
try {
  var prefs = JSON.parse(localStorage.getItem('expense-tracker.preferences') || '{}');
  if (prefs.theme) document.documentElement.dataset.theme = prefs.theme;
} catch (e) {}
