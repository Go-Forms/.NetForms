// Trims the published host (host/) to what the extension ships: SkiaSharp/HarfBuzz natives only for the
// platforms VS Code desktop runs on, no native debug symbols (300 MB of them for Windows alone), and no
// satellite resource assemblies (Roslyn's localized messages - the host reports in English).
const fs = require('fs');
const path = require('path');

//
// NETFORMS_VSCE_TARGET (set by scripts/package-targets.js for `vsce package --target`) narrows the natives to
// that one platform: a platform-specific .vsix is ~10 MB instead of 41 MB (docs/RELEASING.md).
const host = path.join(__dirname, '..', 'host');
fs.copyFileSync(path.resolve(__dirname, '../../THIRD-PARTY-NOTICES.md'), path.join(host, 'THIRD-PARTY-NOTICES.md'));
const targets = {
	'win32-x64': ['win-x64'], 'win32-arm64': ['win-arm64'],
	'linux-x64': ['linux-x64'], 'linux-arm64': ['linux-arm64'],
	'darwin-x64': ['osx'], 'darwin-arm64': ['osx'],
};
const target = process.env.NETFORMS_VSCE_TARGET;
if (target && !targets[target]) throw new Error(`Unknown NETFORMS_VSCE_TARGET ${target}; one of ${Object.keys(targets).join(', ')}.`);
const keep = new Set(target ? targets[target] : ['win-x64', 'win-arm64', 'linux-x64', 'linux-arm64', 'osx']);

const runtimes = path.join(host, 'runtimes');
if (fs.existsSync(runtimes)) {
	for (const rid of fs.readdirSync(runtimes)) {
		if (!keep.has(rid)) fs.rmSync(path.join(runtimes, rid), { recursive: true, force: true });
	}
}

(function walk(dir) {
	for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
		const full = path.join(dir, entry.name);
		if (entry.isDirectory()) walk(full);
		else if (entry.name.endsWith('.pdb') && dir !== host) fs.rmSync(full);
	}
})(host);

for (const entry of fs.readdirSync(host, { withFileTypes: true })) {
	if (!entry.isDirectory() || entry.name === 'runtimes') continue;
	const dir = path.join(host, entry.name);
	if (fs.readdirSync(dir).every(f => f.endsWith('.resources.dll'))) fs.rmSync(dir, { recursive: true, force: true });
}
