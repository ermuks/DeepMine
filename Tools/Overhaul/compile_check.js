// Fast offline C# compile check without launching Unity.
// Copies the Unity-generated csproj files to a temp folder, replaces their explicit
// <Compile> lists with every .cs file now on disk (so new files are included), and runs dotnet build.
// Usage: node Tools/Overhaul/compile_check.js [runtime|editor|editmode|playmode|all]
// Exit code 0 = all requested projects compiled. Errors are printed as file(line,col): message.
'use strict';
const fs = require('fs');
const path = require('path');
const os = require('os');
const { spawnSync } = require('child_process');
const root = path.resolve(__dirname, '..', '..');
const base = path.join(root, 'Assets', 'DeepMinePrototype');
const projects = {
  runtime: { file: 'DeepMine.Runtime.csproj', dir: path.join(base, 'Scripts') },
  editor: { file: 'DeepMine.Editor.csproj', dir: path.join(base, 'Editor') },
  editmode: { file: 'DeepMine.Tests.EditMode.csproj', dir: path.join(base, 'Tests', 'EditMode') },
  playmode: { file: 'DeepMine.Tests.PlayMode.csproj', dir: path.join(base, 'Tests', 'PlayMode') },
};
const want = (process.argv[2] || 'all').toLowerCase();
const names = want === 'all' ? Object.keys(projects) : [want];
const tmp = path.join(os.tmpdir(), 'dm_compile_check_' + (process.env.DM_COMPILE_TAG || 'default'));
fs.mkdirSync(tmp, { recursive: true });
function listCs(dir) {
  const out = [];
  for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
    const p = path.join(dir, e.name);
    if (e.isDirectory()) { out.push(...listCs(p)); }
    else if (e.name.endsWith('.cs')) { out.push(p); }
  }
  return out;
}
function rewrite(key) {
  const p = projects[key];
  let xml = fs.readFileSync(path.join(root, p.file), 'utf8');
  xml = xml.replace(/\s*<Compile Include="[^"]*"\s*\/>/g, '');
  const items = listCs(p.dir).map(f => `    <Compile Include="${f}" />`).join('\n');
  xml = xml.replace('</Project>', `  <ItemGroup>\n${items}\n  </ItemGroup>\n</Project>`);
  xml = xml.replace(/<ProjectReference Include="DeepMine\.Runtime\.csproj"\s*\/>/, `<ProjectReference Include="${path.join(tmp, 'DeepMine.Runtime.csproj')}" />`);
  const objDir = path.join(tmp, 'obj', key) + path.sep;
  const binDir = path.join(tmp, 'bin') + path.sep;
  xml = xml.replace(/<BaseIntermediateOutputPath>[^<]*<\/BaseIntermediateOutputPath>/, `<BaseIntermediateOutputPath>${objDir}</BaseIntermediateOutputPath>`);
  xml = xml.replace(/<OutputPath>[^<]*<\/OutputPath>/, `<OutputPath>${binDir}</OutputPath>`);
  // Analyzer paths and HintPaths are absolute or relative to the project root; keep relative ones working.
  xml = xml.replace(/<BaseDirectory>\.<\/BaseDirectory>/, `<BaseDirectory>${root}</BaseDirectory>`);
  xml = xml.replace(/(Include|HintPath>)"?(Library\\[^"<]*)/g, (m, a, rel) => m.replace(rel, path.join(root, rel)));
  xml = xml.replace(/<HintPath>(Library\\[^<]*)<\/HintPath>/g, (m, rel) => `<HintPath>${path.join(root, rel)}</HintPath>`);
  xml = xml.replace(/<Analyzer Include="(Library\\[^"]*)"/g, (m, rel) => `<Analyzer Include="${path.join(root, rel)}"`);
  fs.writeFileSync(path.join(tmp, p.file), xml);
}
for (const k of Object.keys(projects)) { rewrite(k); }
let failed = false;
for (const k of names) {
  const p = projects[k];
  if (!p) { console.error('unknown project ' + k); process.exit(2); }
  const r = spawnSync('dotnet', ['build', path.join(tmp, p.file), '-nologo', '-v', 'q', '-clp:NoSummary;ErrorsOnly', '/p:TreatWarningsAsErrors=false', '/m:1'], { encoding: 'utf8', maxBuffer: 64 * 1024 * 1024 });
  const lines = (r.stdout + r.stderr).split(/\r?\n/).filter(l => /error/i.test(l));
  const uniq = [...new Set(lines.map(l => l.replace(/\s*\[[^\]]*\.csproj\]\s*$/, '').trim()))];
  if (r.status !== 0) { failed = true; }
  console.log(`[${k}] ${r.status === 0 ? 'OK' : 'FAIL'}${uniq.length ? ' (' + uniq.length + ' error lines)' : ''}`);
  for (const l of uniq.slice(0, 80)) { console.log('  ' + l); }
}
process.exit(failed ? 1 : 0);
