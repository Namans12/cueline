// Speech-friendly numbers for the Presenter strip: 64 <-> "sixty four", so the follower
// can accept either what the script says or what a speech recogniser returns.
(function () {
  const P = (window.Presenter = window.Presenter || {});

  const ONES = ['zero', 'one', 'two', 'three', 'four', 'five', 'six', 'seven', 'eight', 'nine', 'ten',
    'eleven', 'twelve', 'thirteen', 'fourteen', 'fifteen', 'sixteen', 'seventeen', 'eighteen', 'nineteen'];
  const TENS = ['', '', 'twenty', 'thirty', 'forty', 'fifty', 'sixty', 'seventy', 'eighty', 'ninety'];
  const MAX = 999999;

  /** Words for 1..999. */
  const below1000 = n => {
    const out = [];
    if (n >= 100) { out.push(ONES[Math.floor(n / 100)], 'hundred'); n %= 100; }
    if (n >= 20) { out.push(TENS[Math.floor(n / 10)]); n %= 10; }
    if (n > 0) out.push(ONES[n]);
    return out;
  };

  /** A whole number 0 to 999999 as spoken words; null outside that range. */
  function toWords(n) {
    if (!Number.isInteger(n) || n < 0 || n > MAX) return null;
    if (n === 0) return ['zero'];
    const out = [];
    if (n >= 1000) out.push(...below1000(Math.floor(n / 1000)), 'thousand');
    out.push(...below1000(n % 1000));
    return out;
  }

  /** Per token, the alternative token sequences to accept. A percent ("20%") is also its words and "percent". */
  function expand(tokens) {
    return tokens.map(tok => {
      const m = /^#?(\d+)(%?)$/.exec(tok);
      if (!m) return [[tok]];
      const digits = m[1], pct = m[2];
      if (digits.length > 1 && digits[0] === '0') return [[digits + pct]];
      const words = toWords(Number(digits));
      if (!words) return [[digits + pct]];
      return [[digits + pct], pct ? [...words, 'percent'] : words];
    });
  }

  P.numbers = { toWords, expand };
})();
