#!/usr/bin/env node
// usage-statusline.mjs: Claude Code status-line command used by the dev-pipeline toolkit.
//
// Claude Code runs this after each update and passes a JSON document on stdin. We:
//   1. write the subscription usage (5-hour and 7-day windows) and context use to <project>/.dev-pipeline/usage.json,
//      so the agent can read the real numbers (`session-handoff` skill, `/budget`);
//   2. print a one-line status for the user, with a warning when the budget rules say "watch" or "hand off".
// No dependencies. Never fails loudly: a status line must not break the session.
import fs from 'node:fs';
import path from 'node:path';

let raw = '';
process.stdin.setEncoding('utf8');
process.stdin.on('data', (c) => (raw += c));
process.stdin.on('end', () => {
  let d = {};
  try { d = JSON.parse(raw || '{}'); } catch { /* ignore */ }
  const num = (v) => (typeof v === 'number' && isFinite(v) ? v : null);
  const win = (w) => (w ? { used_percentage: num(w.used_percentage), resets_at: num(w.resets_at), resets_at_iso: num(w.resets_at) ? new Date(w.resets_at * 1000).toISOString() : null } : null);
  const rl = d.rate_limits || {};
  const out = {
    captured_at: new Date().toISOString(),
    five_hour: win(rl.five_hour),
    seven_day: win(rl.seven_day),
    spend_limit: rl.spend_limit ? { used_percentage: num(rl.spend_limit.used_percentage), period: rl.spend_limit.period || null } : null,
    context_used_percentage: num(d.context_window?.used_percentage),
    model: d.model?.display_name || null,
    available: !!(rl.five_hour || rl.seven_day || rl.spend_limit),
  };

  const dir = d.workspace?.project_dir || d.workspace?.current_dir || process.cwd();
  const pdir = path.join(dir, '.dev-pipeline');
  let budget = null;
  try {
    if (fs.existsSync(pdir)) {
      const tmp = path.join(pdir, 'usage.json.tmp');
      fs.writeFileSync(tmp, JSON.stringify(out, null, 2));
      fs.renameSync(tmp, path.join(pdir, 'usage.json'));
      const bp = path.join(pdir, 'budget.json');
      if (fs.existsSync(bp)) budget = JSON.parse(fs.readFileSync(bp, 'utf8'));
    }
  } catch { /* ignore */ }

  const pct = (w) => (w && w.used_percentage != null ? Math.round(w.used_percentage) : null);
  const parts = [];
  if (pct(out.five_hour) != null) parts.push(`5h ${pct(out.five_hour)}%`);
  if (pct(out.seven_day) != null) parts.push(`7d ${pct(out.seven_day)}%`);
  if (pct(out.spend_limit) != null) parts.push(`spend ${pct(out.spend_limit)}%`);
  if (out.context_used_percentage != null) parts.push(`ctx ${Math.round(out.context_used_percentage)}%`);
  let line = parts.length ? parts.join(' | ') : 'usage n/a';

  if (budget && budget.window && out[budget.window] && out[budget.window].used_percentage != null) {
    const now = out[budget.window].used_percentage;
    const stop = Number(budget.stop_line ?? 95);
    const watch = Number(budget.watch_at ?? (Number(budget.start_pct) + 0.9 * (stop - Number(budget.start_pct))));
    const handoff = stop - Number(budget.handoff_margin ?? 2);
    if (now >= handoff) line += '  !! HANDOFF NOW (/handoff)';
    else if (now >= watch) line += '  ! watch zone';
    else line += `  budget ${Math.round(now)}/${stop}`;
  }
  process.stdout.write(line + '\n');
});
