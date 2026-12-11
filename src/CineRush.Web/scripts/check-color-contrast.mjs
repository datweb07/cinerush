import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const cssPath = path.resolve(__dirname, "../wwwroot/css/design-system.css");
const cssText = fs.readFileSync(cssPath, "utf8");

function extractBlock(css, selectorRegex) {
  const match = css.match(selectorRegex);
  if (!match) throw new Error(`Block not found for ${selectorRegex}`);
  const vars = {};
  const re = /(--[a-z0-9-]+)\s*:\s*([^;]+);/gi;
  let m;
  while ((m = re.exec(match[1])) !== null) {
    vars[m[1].trim()] = m[2].trim();
  }
  // Resolve var(...) references
  for (let pass = 0; pass < 4; pass++) {
    for (const [k, v] of Object.entries(vars)) {
      const ref = v.match(/^var\((--[a-z0-9-]+)\)$/i);
      if (ref && vars[ref[1]]) {
        vars[k] = vars[ref[1]];
      }
    }
  }
  return vars;
}

function hexToRgb(hex) {
  const clean = hex.replace("#", "").trim();
  if (clean.length === 3) {
    return [
      parseInt(clean[0] + clean[0], 16),
      parseInt(clean[1] + clean[1], 16),
      parseInt(clean[2] + clean[2], 16),
    ];
  }
  if (clean.length === 6) {
    return [
      parseInt(clean.slice(0, 2), 16),
      parseInt(clean.slice(2, 4), 16),
      parseInt(clean.slice(4, 6), 16),
    ];
  }
  throw new Error(`Unsupported hex color: ${hex}`);
}

function relativeLuminance(hex) {
  const [r, g, b] = hexToRgb(hex).map((c) => {
    const s = c / 255;
    return s <= 0.03928 ? s / 12.92 : Math.pow((s + 0.055) / 1.055, 2.4);
  });
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}

function contrastRatio(fgHex, bgHex) {
  const l1 = relativeLuminance(fgHex);
  const l2 = relativeLuminance(bgHex);
  const lighter = Math.max(l1, l2);
  const darker = Math.min(l1, l2);
  return (lighter + 0.05) / (darker + 0.05);
}

const lightTokens = extractBlock(
  cssText,
  /:root,\s*\[data-bs-theme="light"\]\s*\{([\s\S]*?)\n\}/
);
const darkTokens = extractBlock(
  cssText,
  /\[data-bs-theme="dark"\]\s*\{([\s\S]*?)\n\}/
);

const PAIRS = [
  { label: "Primary text on page bg", fg: "--cr-text", bg: "--cr-bg", min: 4.5 },
  { label: "Primary text on card surface", fg: "--cr-text", bg: "--cr-surface", min: 4.5 },
  { label: "Primary text on subtle surface", fg: "--cr-text", bg: "--cr-surface-subtle", min: 4.5 },
  { label: "Muted text on page bg", fg: "--cr-text-muted", bg: "--cr-bg", min: 4.5 },
  { label: "Muted text on card surface", fg: "--cr-text-muted", bg: "--cr-surface", min: 4.5 },
  { label: "Subtle text on page bg", fg: "--cr-text-subtle", bg: "--cr-bg", min: 4.5 },
  { label: "Primary CTA text on primary button", fg: "--cr-primary-text", bg: "--cr-primary", min: 4.5 },
  { label: "Royal link/accent on page bg", fg: "--cr-royal", bg: "--cr-bg", min: 4.5 },
  { label: "Royal link/accent on card surface", fg: "--cr-royal", bg: "--cr-surface", min: 4.5 },
  { label: "Royal hover on page bg", fg: "--cr-royal-hover", bg: "--cr-bg", min: 4.5 },
  { label: "Royal text on Royal button/selected seat", fg: "--cr-royal-text", bg: "--cr-royal", min: 4.5 },
  { label: "Royal text on Royal soft badge/alert", fg: "--cr-royal", bg: "--cr-royal-soft", min: 4.5 },
  { label: "Semantic green text on card surface", fg: "--cr-accent-green", bg: "--cr-surface", min: 4.5 },
  { label: "Semantic green text on green soft bg", fg: "--cr-accent-green", bg: "--cr-accent-green-soft", min: 4.5 },
  { label: "Semantic amber text on card surface", fg: "--cr-accent-yellow-text", bg: "--cr-surface", min: 4.5 },
  { label: "Semantic amber text on amber soft bg", fg: "--cr-accent-yellow-text", bg: "--cr-accent-yellow-soft", min: 4.5 },
  { label: "Semantic red text on card surface", fg: "--cr-accent-red", bg: "--cr-surface", min: 4.5 },
  { label: "Semantic red text on red soft bg", fg: "--cr-accent-red", bg: "--cr-accent-red-soft", min: 4.5 },
  { label: "UI input border on card surface", fg: "--cr-border", bg: "--cr-surface", min: 3.0 },
  { label: "UI Royal focus ring on page bg", fg: "--cr-royal", bg: "--cr-bg", min: 3.0 },
  { label: "UI VIP amber icon/border on card surface", fg: "--cr-accent-yellow", bg: "--cr-surface", min: 3.0 },
  { label: "Tooltip text on tooltip bg", fg: "--cr-tooltip-text", bg: "--cr-tooltip-bg", min: 4.5 },
];

let failures = 0;

for (const [themeName, tokens] of [
  ["LIGHT", lightTokens],
  ["DARK", darkTokens],
]) {
  console.log(`\n=== WCAG 2.1 Contrast Audit (${themeName}) ===`);
  for (const pair of PAIRS) {
    const fg = tokens[pair.fg];
    const bg = tokens[pair.bg];
    if (!fg || !bg) {
      console.error(`  [MISSING] ${pair.label}: ${pair.fg}=${fg}, ${pair.bg}=${bg}`);
      failures++;
      continue;
    }
    const ratio = contrastRatio(fg, bg);
    const ok = ratio >= pair.min;
    const status = ok ? "PASS" : "FAIL";
    console.log(
      `  [${status}] ${pair.label.padEnd(42)} ${fg} on ${bg} -> ${ratio.toFixed(2)}:1 (min ${pair.min}:1)`
    );
    if (!ok) failures++;
  }
}

if (failures > 0) {
  console.error(`\nFAILED: ${failures} contrast check(s) below WCAG AA threshold.`);
  process.exit(1);
}

console.log(`\nALL ${PAIRS.length * 2} WCAG AA contrast checks PASSED across Light & Dark themes!`);
