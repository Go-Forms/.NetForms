// Check the generated pages, including fragment links, before Pages uploads the site.
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const root = fileURLToPath(new URL('../_site/', import.meta.url));
const files = new Set(fs.readdirSync(root, { recursive: true }).map(name => name.split(path.sep).join('/')));
const pages = new Map();
for (const name of files) {
	if (!name.endsWith('.html')) continue;
	const html = fs.readFileSync(path.join(root, name), 'utf8');
	const ids = Array.from(html.matchAll(/\sid="([^"]+)"/g), m => m[1]);
	assert.equal(ids.length, new Set(ids).size, `Duplicate id in ${name}`);
	pages.set(name, { html, ids: new Set(ids) });
}

let checked = 0;
for (const [name, { html }] of pages) {
	for (const [, href] of html.matchAll(/\s(?:href|src)="([^"]*)"/g)) {
		if (/^([a-z]+:|\/\/)/i.test(href)) continue;
		assert(!href.startsWith('/'), `${name}: use a relative URL under GitHub Pages for ${href}`);
		const [target, fragment] = href.split('#');
		let dest = target ? path.posix.join(path.posix.dirname(name), decodeURIComponent(target.split('?')[0])) : name;
		if (dest.endsWith('/')) dest += 'index.html';
		assert(files.has(dest), `${name}: missing target ${href}`);
		if (fragment && pages.has(dest)) {
			assert(pages.get(dest).ids.has(decodeURIComponent(fragment)), `${name}: missing fragment ${href}`);
		}
		checked++;
	}
}

function commands(name) {
	const { html, ids } = pages.get(name);
	assert(ids.has('coverage'), `${name}: no coverage table`);
	const table = html.match(/<div class="table-scroll"><table>([\s\S]*?)<\/table>/)?.[1];
	assert(table, `${name}: no command table`);
	const values = Array.from(table.matchAll(/<code>(.*?)<\/code>/g), m => m[1].replace(/<\/?span>/g, ''));
	assert(values.length > 0, `${name}: command table is empty`);
	return values;
}
assert.deepEqual(commands('ru/docs/index.html'), commands('docs/index.html'), 'Commands differ between locales');
console.log(`Verified ${checked} local links on ${pages.size} pages and matching command lists.`);
