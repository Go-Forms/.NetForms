// NetForms Designer - the webview. It is the editing chrome only: the form is a PNG painted by
// NetForms in the host process, and every rectangle, property and event comes from there. What
// happens here is selection, handles, dragging with snap lines, the property grid and the toolbox;
// each finished gesture becomes one batch of ops the host applies, writes and paints again.
// (Ported in spirit from GoFormsDesigner's media/designer.js, minus its per-control previews.)
(function () {
	'use strict';
	const vscode = acquireVsCodeApi();
	const G = window.NetFormsGeometry;
	const interaction = window.NetFormsInteraction;
	const $ = (id) => document.getElementById(id);
	const el = (tag, cls, text) => {
		const e = document.createElement(tag);
		if (cls) e.className = cls;
		if (text !== undefined) e.textContent = text;
		return e;
	};

	// The UI's strings, translated by the extension's l10n bundle (sent with init); English is the key.
	const L = {};
	const T = (s, ...args) => (L[s] || s).replace(/\{(\d+)\}/g, (_, i) => String(args[i]));

	const saved = vscode.getState() || {};
	const paneDefaults = { toolbox: 190, inspector: 300 };
	const panes = { ...paneDefaults, ...saved.panes };
	const hiddenPanes = new Set(saved.hiddenPanes || []);
	const handles = {};
	const state = {
		view: null,
		toolbox: [],
		notice: null, // why the project's own controls are not in the toolbox (not built, restricted mode)
		selection: [], // ids; the last one is the primary (VS aligns to it); '' is the form
		zoom: saved.zoom || 1,
		tab: saved.tab || 'properties',
		collapsed: new Set(saved.collapsed || []),
		toolboxCollapsed: new Set(saved.toolboxCollapsed || []),
		// The left pane: the toolbox or the Document Outline (decision 185), and the outline's folded nodes.
		leftTab: saved.leftTab === 'outline' ? 'outline' : 'toolbox',
		outlineCollapsed: new Set(saved.outlineCollapsed || []),
		filter: '',
		props: null, // { id, rows }
		events: null,
		openFlags: { id: null, names: new Set() }, // the flags drop-downs left open, kept across edits
		busy: false,
		tabOrder: false,
		tabOrderNext: 0,
		locked: !!saved.locked, // select and inspect, but no drag, resize or arrow-key move
		selectNew: null, // ids present before an add: select whatever appears
		drag: null,
		parseError: null,
		snap: true,
	};

	function remember() {
		vscode.setState({ zoom: state.zoom, tab: state.tab, locked: state.locked, collapsed: [...state.collapsed], toolboxCollapsed: [...state.toolboxCollapsed], leftTab: state.leftTab, outlineCollapsed: [...state.outlineCollapsed],
			panes: { ...panes }, hiddenPanes: [...hiddenPanes] });
	}

	function arrangePanes(active, width) {
		const proposed = { ...panes };
		if (active) proposed[active] = Math.max(1, Math.round(width));
		for (const side of hiddenPanes) proposed[side] = 0;
		const total = $('main').clientWidth;
		const layout = interaction.paneWidths(total, proposed, active);
		for (const [side, handle] of Object.entries(handles)) {
			$(side).hidden = handle.hidden = hiddenPanes.has(side);
			$(side).style.width = layout[side] + 'px';
			handle.setAttribute('aria-valuenow', String(layout[side]));
			handle.setAttribute('aria-valuemax', String(total));
		}
		return layout;
	}

	function setupPanes() {
		for (const side of Object.keys(paneDefaults)) {
			if (handles[side]) continue;
			const left = side === 'toolbox';
			const sign = left ? 1 : -1;
			const handle = handles[side] = el('div', 'pane-handle');
			handle.tabIndex = 0;
			handle.setAttribute('role', 'separator');
			handle.setAttribute('aria-controls', side);
			handle.setAttribute('aria-orientation', 'vertical');
			handle.setAttribute('aria-valuemin', '0');
			handle.setAttribute('aria-label', left ? T('Toolbox width') : T('Properties pane width'));
			handle.title = T('Drag or use the arrow keys to resize. Double-click to reset.');
			if (left) $('toolbox').after(handle); else $('inspector').before(handle);
			const commit = (width) => {
				panes[side] = arrangePanes(side, width)[side];
				remember();
			};
			const reset = () => { panes[side] = paneDefaults[side]; arrangePanes(); remember(); };
			handle.addEventListener('dblclick', reset);
			handle.addEventListener('keydown', (event) => {
				event.stopPropagation();
				if (event.key === 'Home') reset();
				else if (event.key === 'ArrowLeft' || event.key === 'ArrowRight')
					commit($(side).offsetWidth + sign * (event.key === 'ArrowLeft' ? -1 : 1) * (event.shiftKey ? 1 : 10));
				else return;
				event.preventDefault();
			});
			interaction.bindDrag(handle, (down) => {
				const start = $(side).offsetWidth;
				const width = (event) => start + sign * (event.clientX - down.clientX);
				handle.classList.add('dragging');
				return {
					move: (event) => arrangePanes(side, width(event)),
					finish: (event) => {
						handle.classList.remove('dragging');
						if (event) commit(width(event)); else arrangePanes();
					},
				};
			});
		}
		arrangePanes();
	}

	function togglePane(side) {
		if (hiddenPanes.has(side)) hiddenPanes.delete(side); else hiddenPanes.add(side);
		arrangePanes();
		remember();
		renderToolbar();
	}

	window.addEventListener('resize', () => arrangePanes());

	function post(message) { vscode.postMessage(message); }

	function apply(ops, select) {
		if (!ops.length) return;
		if (state.view?.language && ops.some(({ op }) => !['setBounds', 'setForm', 'setProp', 'resetProp', 'setItems', 'setImage'].includes(op))) {
			state.selectNew = null;
			toast(T('Select the default language to change the form structure or a shared property.'), 'error');
			renderStage();
			return;
		}
		state.busy = true;
		document.body.style.cursor = 'progress';
		post({ type: 'apply', ops, select });
	}

	// --- messages ---------------------------------------------------------------------------------

	window.addEventListener('message', (e) => {
		const m = e.data;
		switch (m.type) {
			case 'init':
				Object.assign(L, m.strings || {});
				setupPanes();
				state.toolbox = m.toolbox || [];
				state.notice = m.notice || null;
				state.snap = m.snap !== false;
				receiveView(m.view, null);
				renderToolbox();
				break;
			case 'view':
				receiveView(m.view, m.select);
				break;
			case 'toolbox':
				// The project was built, or a control library added or removed (decision 157).
				state.toolbox = m.toolbox || [];
				state.notice = m.notice || null;
				renderToolbox();
				break;
			case 'properties':
				if (m.id === primaryId()) {
					state.props = { id: m.id, rows: m.rows };
					if (state.tab === 'properties') renderInspector();
					// An open smart tag shows the same properties.
					if (state.smartOpen === m.id) refreshSelection();
				}
				break;
			case 'events':
				if (m.id === primaryId()) { state.events = { id: m.id, rows: m.rows }; if (state.tab === 'events') renderInspector(); }
				break;
			case 'copied':
				toast(T('Copied: {0}', m.count), 'info');
				break;
			case 'error':
				done();
				state.selectNew = null;
				toast(L[m.message] || m.message, 'error');
				renderToolbar();
				renderStage();
				requestInspector(); // the grid shows the value that stands, not the one refused
				break;
			case 'parseError':
				done();
				state.parseError = m;
				renderAll();
				break;
		}
	});

	function done() { state.busy = false; document.body.style.cursor = ''; }

	function receiveView(view, select) {
		done();
		const hadError = !!state.parseError;
		state.parseError = null;
		const before = state.selectNew;
		const selectedBefore = state.selection.join('\n');
		state.view = view;
		if (view.select && view.select.length) {
			// A paste or duplicate names what it made.
			state.selection = view.select.slice();
			state.selectNew = null;
		} else if (before) {
			const fresh = allIds().filter((id) => !before.has(id));
			if (fresh.length) state.selection = [fresh.find((id) => itemById(id)?.kind !== 'nested') || fresh[0]];
			state.selectNew = null;
		} else if (select) {
			state.selection = select;
		}
		const ids = new Set(allIds());
		state.selection = state.selection.filter((id) => id === '' || ids.has(id));
		if (!state.selection.length) state.selection = [''];
		// The same selection after an edit: the inspector stays as it is (scrolled, a drop-down open, the
		// focus in the next field) until the fresh values arrive, instead of blinking through "Loading…".
		const same = !hadError && state.selection.join('\n') === selectedBefore && (state.tab === 'events' ? state.events : state.props);
		if (!same) {
			state.props = null;
			state.events = null;
		}
		renderToolbar();
		renderStage();
		renderTray();
		if (!same) renderInspector();
		renderStatus();
		requestInspector();
	}

	function allIds() {
		if (!state.view) return [];
		return state.view.items.map((i) => i.id).concat(state.view.tray.map((t) => t.id));
	}

	function itemById(id) { return state.view && state.view.items.find((i) => i.id === id); }
	function trayById(id) { return state.view && state.view.tray.find((t) => t.id === id); }
	function primaryId() { return state.selection.length ? state.selection[state.selection.length - 1] : ''; }
	function shortType(t) { return (t || '').split('.').pop(); }

	function requestInspector() {
		const id = primaryId();
		if (state.tab === 'events') post({ type: 'events', id });
		if (state.tab === 'properties' || state.smartOpen === id) post({ type: 'properties', id });
	}

	// --- layout -----------------------------------------------------------------------------------

	function renderAll() {
		renderToolbar();
		renderStage();
		renderTray();
		renderInspector();
		renderStatus();
	}

	function button(label, title, onClick, opts) {
		const b = el('button', opts && opts.on ? 'on' : '', label);
		b.title = title;
		if (opts && opts.disabled) b.disabled = true;
		b.addEventListener('click', onClick);
		return b;
	}

	let languageOptions;
	function languagePicker(languages, value, commit) {
		if (!languageOptions) {
			languageOptions = el('select', 'language');
			languageOptions.setAttribute('aria-label', T('Form language'));
			languageOptions.title = T('Form language');
			const locale = document.documentElement.lang || 'en';
			const names = new Intl.DisplayNames([locale], { type: 'language' });
			const fallback = el('option', '', T('Default language'));
			fallback.value = '(Default)';
			languageOptions.append(fallback);
			for (const code of languages) {
				if (code === '(Default)') continue;
				let label = code;
				try { label = code + ' · ' + names.of(code); } catch { /* A .NET-specific locale. */ }
				const opt = el('option', '', label);
				opt.value = code;
				languageOptions.append(opt);
			}
		}
		const picker = languageOptions.cloneNode(true);
		picker.value = value || '(Default)';
		picker.addEventListener('change', () => commit(picker.value));
		return picker;
	}

	function renderToolbar() {
		const bar = $('toolbar');
		bar.textContent = '';
		const v = state.view;
		bar.append(
			button('↶', T('Undo (Ctrl+Z)'), () => post({ type: 'undo' }), { disabled: !v || !v.canUndo }),
			button('↷', T('Redo (Ctrl+Y)'), () => post({ type: 'redo' }), { disabled: !v || !v.canRedo }),
			el('span', 'sep'),
			button('−', T('Zoom out'), () => setZoom(state.zoom / 1.25)),
			el('span', 'zoom', Math.round(state.zoom * 100) + '%'),
			button('+', T('Zoom in'), () => setZoom(state.zoom * 1.25)),
			button('1:1', T('Actual size'), () => setZoom(1)),
			el('span', 'sep'),
			button('🔒', T('Lock: select and inspect, but refuse every drag and resize'), () => toggleLock(), { on: state.locked }),
			button('⇥', T('Tab order: click the controls in the order the Tab key should visit them'), () => toggleTabOrder(), { on: state.tabOrder }),
			button('⬒', T('Bring to front'), () => zorder('bringToFront'), { disabled: v?.language || !movableSelection().length }),
			button('⬓', T('Send to back'), () => zorder('sendToBack'), { disabled: v?.language || !movableSelection().length }),
			el('span', 'sep'),
			button('▶', T('Run the project (dotnet run)'), () => post({ type: 'run' })),
			button('{ }', T('View code (F7)'), () => post({ type: 'viewCode' })),
			button('≡', T('Open as text'), () => post({ type: 'openAsText' })),
			el('span', 'sep'),
			button('◧', hiddenPanes.has('toolbox') ? T('Show toolbox') : T('Hide toolbox'), () => togglePane('toolbox')),
			button('◨', hiddenPanes.has('inspector') ? T('Show properties') : T('Hide properties'), () => togglePane('inspector')),
		);
		if (v?.languages) {
			bar.append(el('span', 'sep'), languagePicker(v.languages, v.language,
				(value) => apply([{ op: 'setProp', id: '', prop: 'Language', value }], state.selection)));
		}
	}

	function setZoom(z) {
		state.zoom = Math.min(4, Math.max(0.25, Math.round(z * 100) / 100));
		remember();
		renderToolbar();
		renderStage();
	}

	function zorder(op) {
		apply(movableSelection().map((id) => ({ op, id })), state.selection);
	}

	// --- clipboard: cut, copy, paste, duplicate, delete ------------------------------------------------

	/** What the clipboard commands act on: the selected components (the form and a control's parts are not). */
	function clipIds() {
		return state.selection.filter((id) => id !== '' && itemById(id)?.kind !== 'nested');
	}

	/** Sends a request that changes the form and answers with a view (or an error). */
	function busyPost(message) {
		if (state.busy) return;
		state.busy = true;
		document.body.style.cursor = 'progress';
		post(message);
	}

	function copySelection() {
		const ids = clipIds();
		if (ids.length) post({ type: 'copy', ids });
	}

	function cutSelection() {
		const ids = clipIds();
		if (ids.length) busyPost({ type: 'cut', ids, select: [parentOfSelection()] });
	}

	/** Paste goes into what is selected: the host puts controls in its container, items in its strip or menu. */
	function pasteClipboard() {
		busyPost({ type: 'paste', parent: primaryId() });
	}

	function duplicateSelection() {
		const ids = clipIds();
		if (ids.length) busyPost({ type: 'duplicate', ids });
	}

	function deleteSelection() {
		const ids = clipIds();
		if (ids.length) apply(ids.map((id) => ({ op: 'remove', id })), [parentOfSelection()]);
	}

	function parentOfSelection() {
		const it = itemById(primaryId());
		return it ? it.parent : '';
	}

	function toggleLock() {
		state.locked = !state.locked;
		remember();
		renderToolbar();
		renderStage();
	}

	function toggleTabOrder() {
		state.tabOrder = !state.tabOrder;
		state.tabOrderNext = 0;
		renderToolbar();
		renderStage();
	}

	// --- toolbox ----------------------------------------------------------------------------------

	function renderToolbox() {
		const box = $('toolbox');
		box.textContent = '';
		const tabs = el('div', 'left-tabs');
		for (const [tab, label, title] of [['toolbox', T('Toolbox'), T('Toolbox')], ['outline', T('Outline'), T('Document Outline')]]) {
			const b = el('button', 'left-tab' + (state.leftTab === tab ? ' on' : ''), label);
			b.title = title;
			b.dataset.tab = tab;
			b.addEventListener('click', () => { state.leftTab = tab; remember(); renderToolbox(); });
			tabs.append(b);
		}
		box.append(tabs);
		if (state.leftTab === 'outline') {
			const outline = el('div', 'outline');
			box.append(outline);
			renderOutline(outline);
			return;
		}
		const search = el('input', 'search');
		search.placeholder = T('Search toolbox');
		search.value = state.filter;
		search.addEventListener('input', () => { state.filter = search.value.toLowerCase(); renderToolboxGroups(groups); });
		const groups = el('div');
		// The project's controls and libraries: add one, or build and read them again.
		const actions = el('div', 'tb-actions');
		const add = el('button', 'tb-action', '+ ' + T('Control Library…'));
		add.title = T('Add Control Library: a NuGet package, a .dll, another project, a folder of this one');
		add.addEventListener('click', () => post({ type: 'addLibrary' }));
		const rescan = el('button', 'tb-action', '↻');
		rescan.title = T('Rescan Toolbox: build the project and read its controls again');
		rescan.addEventListener('click', () => post({ type: 'rescan' }));
		actions.append(add, rescan);
		box.append(search, actions);
		if (state.notice) box.append(el('div', 'tb-notice', state.notice));
		box.append(groups);
		renderToolboxGroups(groups);
	}

	// --- Document Outline (decision 185) -------------------------------------------------------------

	/**
	 * The form's controls as a tree, as VS's Document Outline shows them: each container's controls front-most first
	 * (their z-order, the docking order), a strip's items under it. A click selects; a drag onto a node puts the
	 * control into it, above or below one puts it in that place among its siblings.
	 */
	function renderOutline(host) {
		host = host || document.querySelector('#toolbox .outline');
		if (!host || !state.view) return;
		host.textContent = '';
		const items = state.view.items.filter((i) => i.kind === 'control' || i.kind === 'nested' || i.kind === 'item');
		const children = new Map();
		for (const it of items) {
			if (!children.has(it.parent)) children.set(it.parent, []);
			children.get(it.parent).push(it);
		}
		// The view lists controls back to front (the paint order): the outline shows the front first.
		for (const [, list] of children) if (list.length && list[0].kind !== 'item') list.reverse();
		const node = (it, depth) => {
			const id = it ? it.id : '';
			const kids = children.get(id) || [];
			const row = el('div', 'ol-node' + (state.selection.includes(id) ? ' selected' : '') + (it && !it.visible ? ' hidden-node' : ''));
			row.style.paddingLeft = (4 + depth * 14) + 'px';
			row.dataset.id = id;
			const fold = el('span', 'ol-fold', kids.length ? (state.outlineCollapsed.has(id) ? '▸' : '▾') : '');
			fold.addEventListener('click', (e) => {
				e.stopPropagation();
				if (state.outlineCollapsed.has(id)) state.outlineCollapsed.delete(id); else state.outlineCollapsed.add(id);
				remember();
				renderOutline();
			});
			row.append(fold, el('span', 'ol-name', it ? it.id : state.view.className), el('span', 'ol-type', ' ' + shortType(it ? it.type : '')));
			row.title = it ? `${it.id} (${shortType(it.type)})` : state.view.className;
			row.addEventListener('click', (e) => select(id, e.ctrlKey || e.shiftKey));
			row.addEventListener('contextmenu', (e) => { e.preventDefault(); onContextMenu(e, id); });
			if (it && it.kind === 'control' && !state.locked) {
				row.draggable = true;
				row.addEventListener('dragstart', (e) => { e.dataTransfer.setData('text/netforms-outline', id); e.dataTransfer.effectAllowed = 'move'; state.outlineDrag = id; });
				row.addEventListener('dragend', () => { state.outlineDrag = null; });
			}
			row.addEventListener('dragover', (e) => {
				const zone = outlineZone(e, row, it);
				clearOutlineMarks(host);
				if (!zone) return;
				e.preventDefault();
				row.classList.add('ol-' + zone);
			});
			row.addEventListener('dragleave', () => row.classList.remove('ol-before', 'ol-after', 'ol-into'));
			row.addEventListener('drop', (e) => {
				const zone = outlineZone(e, row, it);
				clearOutlineMarks(host);
				if (!zone) return;
				e.preventDefault();
				outlineDrop(state.outlineDrag, it, zone);
			});
			host.append(row);
			if (!state.outlineCollapsed.has(id)) for (const k of kids) node(k, depth + 1);
		};
		node(null, 0);
	}

	function clearOutlineMarks(host) {
		host.querySelectorAll('.ol-before, .ol-after, .ol-into').forEach((n) => n.classList.remove('ol-before', 'ol-after', 'ol-into'));
	}

	/** Where a dragged control would go over a node: "into" a container, "before" or "after" a control; null for nowhere. */
	function outlineZone(e, row, target) {
		const id = state.outlineDrag;
		if (!id) return null;
		const targetId = target ? target.id : '';
		// Not onto itself or into what it contains.
		for (let cur = target; cur; cur = itemById(cur.parent)) if (cur.id === id) return null;
		const r = row.getBoundingClientRect();
		const y = (e.clientY - r.top) / r.height;
		const canInto = !target || target.container;
		const canBeside = !!target && target.kind === 'control';
		if (canBeside && y < 0.3) return 'before';
		if (canBeside && y > 0.7) return 'after';
		if (canInto && targetId !== (itemById(id) || {}).parent) return 'into';
		return canBeside ? (y < 0.5 ? 'before' : 'after') : null;
	}

	function outlineDrop(id, target, zone) {
		const it = itemById(id);
		if (!it) return;
		const ops = [];
		if (zone === 'into') {
			ops.push({ op: 'setParent', id, parent: target ? target.id : '', x: it.left, y: it.top });
		} else {
			const parent = target.parent;
			// The siblings front-most first, without the one moved: its place is the target's, or the one after.
			const siblings = state.view.items.filter((i) => i.parent === parent && i.kind === 'control' && i.id !== id).reverse();
			const index = siblings.findIndex((s) => s.id === target.id) + (zone === 'after' ? 1 : 0);
			if (it.parent !== parent) ops.push({ op: 'setParent', id, parent, x: it.left, y: it.top });
			ops.push({ op: 'setChildIndex', id, index });
		}
		apply(ops, [id]);
	}

	function renderToolboxGroups(host) {
		host.textContent = '';
		for (const cat of state.toolbox) {
			const items = cat.items.filter((i) => !state.filter || i.name.toLowerCase().includes(state.filter));
			if (!items.length) continue;
			const g = el('div', 'tb-group' + (state.toolboxCollapsed.has(cat.name) && !state.filter ? ' collapsed' : ''));
			const head = el('div', 'tb-head' + (cat.library ? ' library' : ''), cat.library ? cat.name : T(cat.name));
			head.addEventListener('click', () => {
				if (state.toolboxCollapsed.has(cat.name)) state.toolboxCollapsed.delete(cat.name); else state.toolboxCollapsed.add(cat.name);
				remember();
				g.classList.toggle('collapsed');
			});
			const list = el('div', 'tb-items');
			for (const error of cat.errors || []) list.append(el('div', 'tb-error', error));
			for (const item of items) {
				const row = el('button', 'tb-item' + (item.unavailable ? ' unavailable' : ''));
				if (item.icon) {
					const icon = el('img', 'tb-icon');
					icon.src = 'data:image/png;base64,' + item.icon;
					icon.alt = '';
					icon.draggable = false;
					row.append(icon);
				} else if (cat.library) {
					row.append(el('span', 'tb-icon tb-default-icon', '⚙'));
				}
				row.append(document.createTextNode(item.name));
				if (item.tray) row.append(el('span', 'tray-mark', '  ' + T('(tray)')));
				if (item.unavailable) {
					row.title = item.unavailable;
					row.addEventListener('click', () => toast(item.unavailable, 'info'));
				} else {
					row.title = (cat.library ? item.type + '\n' : '') + (item.tray ? T('Click to add to the component tray') : T('Click to add to the selected container, or drag onto the form'));
					bindToolboxItem(row, item);
				}
				list.append(row);
			}
			g.append(head, list);
			host.append(g);
		}
	}

	// Pointer capture keeps the drag in this webview, including in hosts that intercept HTML drops.
	function bindToolboxItem(row, item) {
		interaction.bindToolboxButton(row, () => addFromToolbox(item), item.tray ? null : () => {
			if (!state.canvas || state.busy) return null;
			const canvas = state.canvas;
			let preview;
			function point(e) {
				if (state.canvas !== canvas || !canvas.isConnected || !state.view) return null;
				const box = canvas.getBoundingClientRect();
				return e.clientX >= box.left && e.clientX < box.right && e.clientY >= box.top &&
					e.clientY < box.bottom && canvas.contains(document.elementFromPoint(e.clientX, e.clientY)) ? canvasPoint(e) : null;
			}
			function move(e) {
				if (!preview) {
					preview = el('div', 'tb-drag', item.name);
					document.body.append(preview);
				}
				preview.style.left = (e.clientX + 10) + 'px';
				preview.style.top = (e.clientY + 10) + 'px';
				const p = point(e);
				const target = p && G.dropTarget(state.view.items, p.x, p.y, new Set(), !!item.strip);
				const cell = target?.table && G.cellAt(target.table, p.x, p.y);
				showCellTarget(cell ? G.cellRect(target.table, cell.column, cell.row) : null);
				showFlowBar(target?.flow ? flowDrop(target, p, null).bar : null);
			}
			function finish(e) {
				const p = e && point(e);
				preview?.remove();
				showCellTarget(null);
				showFlowBar(null);
				if (p) onToolboxDrop(item, p);
			}
			return { move, finish };
		});
	}

	/** A click in the toolbox adds into the selected container (or the selected control's container), near its top left. */
	function addFromToolbox(item) {
		if (!state.view) return;
		state.selectNew = new Set(allIds());
		if (item.tray) { apply([{ op: 'add', type: item.type }]); return; }
		let target = itemById(primaryId());
		// A TabControl takes new controls on the page it shows, as in VS.
		if (target && target.tabs) target = state.view.items.find((i) => i.parent === target.id && i.visible && i.container) || target;
		// A selected ToolStripContainer takes a strip into its top panel and anything else into its middle.
		if (target && target.type === 'System.Windows.Forms.ToolStripContainer') target = itemById(target.id + (item.strip ? '.TopToolStripPanel' : '.ContentPanel')) || target;
		if (target && !target.container) target = itemById(target.parent);
		// A ToolStripPanel takes strips only; anything else goes where the panel's container is.
		while (target && target.strips && !item.strip) target = itemById(target.parent);
		if (target && target.type === 'System.Windows.Forms.ToolStripContainer') target = itemById(target.id + '.ContentPanel') || target;
		if (target && target.strips) {
			// Into the first row, after the strips already there.
			apply([{ op: 'add', type: item.type, parent: target.id, x: 0, y: 0 }]);
			return;
		}
		const siblings = state.view.items.filter((i) => i.parent === (target ? target.id : '') && i.kind === 'control');
		const offset = 12 + (siblings.length % 8) * 8;
		apply([{ op: 'add', type: item.type, parent: target ? target.id : '', x: offset, y: offset }]);
	}

	// --- stage: the form ------------------------------------------------------------------------

	function renderStage() {
		const stage = $('stage');
		stage.textContent = '';
		if (state.parseError) { renderParseError(stage); return; }
		const v = state.view;
		if (!v) { stage.append(el('div', '', T('Opening the form…'))); return; }

		const frame = el('div', 'form-frame');
		frame.style.transform = `scale(${state.zoom})`;
		const title = el('div', 'form-title' + (state.selection.includes('') ? ' selected' : ''));
		title.append(el('span', 'caption', v.text || v.className), el('span', 'caption-buttons', '–▢✕'));
		title.addEventListener('mousedown', (e) => { if (e.button === 0) select('', e.ctrlKey || e.shiftKey); });
		title.addEventListener('contextmenu', (e) => onContextMenu(e, ''));

		const canvas = el('div', 'canvas');
		canvas.style.width = v.width + 'px';
		canvas.style.height = v.height + 'px';
		const img = el('img', 'picture');
		img.src = 'data:image/png;base64,' + v.png;
		img.width = v.width;
		img.height = v.height;
		img.draggable = false;
		canvas.append(img);

		const owners = new Set((v.dropDowns || []).map((d) => d.owner));
		for (const it of v.items) {
			if (!it.visible) continue;
			if (it.kind === 'dropdown') {
				// An open menu: NetForms's picture of it, over the form, under the hits of its items.
				const d = (v.dropDowns || []).find((x) => x.owner === it.id && x.x === it.x && x.y === it.y);
				if (d) {
					const pic = el('img', 'dd-picture');
					pic.src = 'data:image/png;base64,' + d.png;
					pic.draggable = false;
					place(pic, d);
					canvas.append(pic);
				}
			}
			const inMenu = it.kind === 'dropdown' || (it.kind === 'item' && owners.has(it.parent));
			// A docked control sits where its dock puts it: a dashed outline says dragging it does nothing.
			const hit = el('div', 'hit' + (it.kind === 'item' ? ' item-kind' : '') + (inMenu ? ' in-menu' : '') + (it.kind === 'dropdown' ? ' dropdown-kind' : '') + (it.dock && it.dock !== 'None' && it.kind === 'control' && !it.cell ? ' docked' : ''));
			hit.dataset.id = it.id;
			place(hit, it);
			hit.title = `${it.id} (${shortType(it.type)})`;
			if (state.selection.includes(it.id)) hit.classList.add(it.id === primaryId() ? 'primary' : 'selected');
			canvas.append(hit);
		}
		for (const it of v.items) if (it.visible && it.table) drawTableGrid(canvas, it);
		for (const it of v.items) {
			if (!it.visible || !it.splitter) continue;
			// Shows the resize cursor over a SplitContainer's splitter; the press goes on to the canvas.
			const grip = el('div', 'split-grip');
			place(grip, { x: it.splitter[0], y: it.splitter[1], w: it.splitter[2], h: it.splitter[3] });
			grip.style.cursor = it.splitterVertical ? 'col-resize' : 'row-resize';
			canvas.append(grip);
		}
		if (!state.drag) drawHandles(canvas);
		if (state.tabOrder) drawTabBadges(canvas);

		for (const edge of ['e', 's', 'se']) {
			const grip = el('div', 'form-grip ' + edge);
			grip.style.left = (edge === 's' ? v.width / 2 : v.width) - 3 + 'px';
			grip.style.top = (edge === 'e' ? v.height / 2 : v.height) - 3 + 'px';
			grip.addEventListener('mousedown', (e) => startFormResize(e, edge));
			canvas.append(grip);
		}

		canvas.addEventListener('mousedown', onCanvasDown);
		canvas.addEventListener('contextmenu', (e) => {
			const p = canvasPoint(e);
			const hit = G.hitTest(state.view.items, p.x, p.y);
			onContextMenu(e, hit ? hit.id : '', p);
		});
		canvas.addEventListener('dblclick', onCanvasDoubleClick);
		frame.append(title, canvas);
		stage.append(frame);
		// An open menu may hang below or beside the form.
		const right = Math.max(v.width, ...(v.dropDowns || []).map((d) => d.x + d.w));
		const bottom = Math.max(v.height, ...(v.dropDowns || []).map((d) => d.y + d.h));
		stage.style.minWidth = (right + 2) * state.zoom + 48 + 'px';
		stage.style.minHeight = (bottom + 32) * state.zoom + 48 + 'px';
		state.canvas = canvas;
		if (state.leftTab === 'outline') renderOutline();
	}

	// --- TableLayoutPanel: the grid, its cells and its boundaries -------------------------------------

	/**
	 * A table's cells as the VS designer shows them: dashed lines where the table draws no borders of its own,
	 * and grips on the boundaries between columns and between rows - dragged, they resize the two tracks.
	 */
	function drawTableGrid(canvas, it) {
		const t = G.tableTracks(it.table);
		const x1 = t.columns.lines[0], x2 = t.columns.end, y1 = t.rows.lines[0], y2 = t.rows.end;
		if (!it.table.border) {
			for (const x of t.columns.lines) { const l = el('div', 'tl-line v'); place(l, { x, y: y1, w: 0, h: y2 - y1 }); canvas.append(l); }
			for (const y of t.rows.lines) { const l = el('div', 'tl-line h'); place(l, { x: x1, y, w: x2 - x1, h: 0 }); canvas.append(l); }
		}
		if (state.locked || state.tabOrder) return;
		const grip = (columns, i) => {
			const g = el('div', 'tl-grip ' + (columns ? 'v' : 'h'));
			const at = (columns ? t.columns : t.rows).lines[i + 1] + Math.floor(it.table.border / 2);
			if (columns) place(g, { x: at - 3, y: y1, w: 7, h: y2 - y1 });
			else place(g, { x: x1, y: at - 3, w: x2 - x1, h: 7 });
			g.title = T('Drag to resize the {0}', columns ? T('columns') : T('rows'));
			g.addEventListener('mousedown', (e) => startTrackResize(e, it, columns, i));
			canvas.append(g);
		};
		for (let i = 0; i + 1 < it.table.columns.length; i++) grip(true, i);
		for (let i = 0; i + 1 < it.table.rows.length; i++) grip(false, i);
	}

	/** The highlighted cell under a drop (null removes it). */
	function showCellTarget(rect) {
		const canvas = state.canvas;
		if (!canvas) return;
		canvas.querySelectorAll('.cell-target').forEach((n) => n.remove());
		if (!rect) return;
		const n = el('div', 'cell-target');
		place(n, rect);
		canvas.append(n);
	}

	// --- FlowLayoutPanel: the order of the flow ------------------------------------------------------

	/** The controls of a flow in flow order (first in Controls first), but for `skip`. */
	function flowChildren(flow, skip) {
		return state.view.items
			.filter((i) => i.parent === flow.id && i.kind === 'control' && i.flowIndex !== undefined && i.flowIndex !== null && !(skip && skip.has(i.id)))
			.sort((a, b) => a.flowIndex - b.flowIndex);
	}

	/** Where a drop goes in a flow: the insertion index among its controls (but for `skip`) and the mark to draw. */
	function flowDrop(flow, p, skip) {
		const kids = flowChildren(flow, skip);
		const ins = G.flowInsert(kids, p.x, p.y, flow.flow);
		const c = containerRect(flow.id);
		return { index: ins.index, order: kids.map((k) => k.id), bar: ins.bar || { x: c.x + c.padding[0] + 3, y: c.y + c.padding[1] + 3, w: 2, h: 23 } };
	}

	/** The insertion mark of a flow (null removes it). */
	function showFlowBar(rect) {
		const canvas = state.canvas;
		if (!canvas) return;
		canvas.querySelectorAll('.flow-bar').forEach((n) => n.remove());
		if (!rect) return;
		const n = el('div', 'flow-bar');
		place(n, rect);
		canvas.append(n);
	}

	function startTrackResize(e, it, columns, index) {
		if (e.button !== 0 || state.busy || state.locked) return;
		e.stopPropagation();
		e.preventDefault();
		const styles = columns ? it.table.columnStyles : it.table.rowStyles;
		const sizes = columns ? it.table.columns : it.table.rows;
		const start = canvasPoint(e);
		const line = (columns ? G.tableTracks(it.table).columns : G.tableTracks(it.table).rows).lines[index + 1];
		state.drag = { kind: 'tracks', styles };
		const move = (ev) => {
			const p = canvasPoint(ev);
			const delta = Math.max(-sizes[index], Math.min(sizes[index + 1], columns ? p.x - start.x : p.y - start.y));
			state.drag.styles = G.resizeTracks(styles, sizes, index, delta);
			const canvas = state.canvas;
			canvas.querySelectorAll('.ghost').forEach((n) => n.remove());
			const g = el('div', 'ghost');
			const t = G.tableTracks(it.table);
			if (columns) place(g, { x: line + delta, y: t.rows.lines[0], w: 1, h: t.rows.end - t.rows.lines[0] });
			else place(g, { x: t.columns.lines[0], y: line + delta, w: t.columns.end - t.columns.lines[0], h: 1 });
			canvas.append(g);
			renderStatus(`${it.id}: ${columns ? T('columns') : T('rows')} ${index + 1}: ${state.drag.styles[index]}  ·  ${index + 2}: ${state.drag.styles[index + 1]}`);
		};
		window.addEventListener('mousemove', move);
		window.addEventListener('mouseup', () => {
			window.removeEventListener('mousemove', move);
			const next = state.drag.styles;
			state.drag = null;
			if (next.join('\n') === styles.join('\n')) { renderStage(); renderStatus(); return; }
			apply([{ op: 'setStyles', id: it.id, prop: columns ? 'ColumnStyles' : 'RowStyles', values: next }], state.selection);
		}, { once: true });
	}

	/**
	 * Columns (rows) of a table with one inserted before `at` (sized as the track it copies) or the one at
	 * `at` removed: a setStyles op that says which old track each line is, so the controls go along.
	 */
	function tracksOp(it, columns, at, insert) {
		const styles = columns ? it.table.columnStyles : it.table.rowStyles;
		const values = styles.slice(), ids = styles.map((_, i) => '#' + i);
		if (insert) { values.splice(at, 0, styles[Math.min(at, styles.length - 1)]); ids.splice(at, 0, ''); }
		else { values.splice(at, 1); ids.splice(at, 1); }
		return { op: 'setStyles', id: it.id, prop: columns ? 'ColumnStyles' : 'RowStyles', values, ids };
	}

	function place(node, r) {
		node.style.left = r.x + 'px';
		node.style.top = r.y + 'px';
		node.style.width = r.w + 'px';
		node.style.height = r.h + 'px';
	}

	function renderParseError(stage) {
		const box = el('div', 'parse-error');
		box.append(el('h2', '', T('The designer cannot open this file')));
		const where = state.parseError.line ? T(' (line {0}, column {1})', state.parseError.line, state.parseError.column) : '';
		box.append(el('p', '', T('InitializeComponent contains something the designer does not interpret{0}. Fix it in the text editor; the designer reopens when the file is saved.', where)));
		box.append(el('pre', '', state.parseError.message));
		box.append(button(T('Open as text'), T('Open the file in the text editor'), () => post({ type: 'openAsText' })));
		stage.append(box);
	}

	/** Mouse position in form client coordinates (the canvas is scaled by the zoom). */
	function canvasPoint(e) {
		const r = state.canvas.getBoundingClientRect();
		return { x: Math.round((e.clientX - r.left) / state.zoom), y: Math.round((e.clientY - r.top) / state.zoom) };
	}

	function select(id, additive) {
		if (additive && id !== '') {
			const i = state.selection.indexOf(id);
			const without = state.selection.filter((s) => s !== '');
			if (i >= 0) state.selection = without.filter((s) => s !== id);
			else state.selection = without.concat([id]);
			if (!state.selection.length) state.selection = [''];
		} else {
			state.selection = [id];
		}
		selectionChanged();
	}

	/** Several at once (a selection rectangle); the first is the primary one. */
	function selectAll(ids) {
		state.selection = ids.length ? ids.slice() : [''];
		selectionChanged();
	}

	function selectionChanged() {
		if (state.pendingEditor?.id !== primaryId()) state.pendingEditor = null;
		if (state.smartOpen && !(state.selection.length === 1 && state.selection[0] === state.smartOpen)) state.smartOpen = null;
		state.props = null;
		state.events = null;
		refreshSelection();
		renderTray();
		renderToolbar();
		renderInspector();
		renderStatus();
		requestInspector();
		syncMenu();
	}

	/**
	 * Menus open where VS opens them: a selected menu item with items of its own shows them (a sub-menu to the
	 * right), a selected item inside a menu keeps that menu open, a ContextMenuStrip selected in the tray opens at
	 * the top left of the form; selecting anything else closes them. The host paints the menus; a request goes
	 * only when what is open would change (a rebuilt canvas between two clicks would swallow a double-click).
	 */
	function syncMenu() {
		const v = state.view;
		if (!v || state.selection.length !== 1) return;
		const id = primaryId();
		const owners = (v.dropDowns || []).map((d) => d.owner);
		const last = owners[owners.length - 1];
		const it = itemById(id), tray = trayById(id);
		let want = null; // null: leave the menus as they are
		if (it && it.kind === 'item' && it.hasDropDown) want = last === id ? null : id;
		else if (it && it.kind === 'item' && owners.includes(it.parent)) want = last === it.parent ? null : id;
		else if (it && it.kind === 'dropdown') want = null;
		else if (tray && /ContextMenuStrip$|ToolStripDropDown(Menu)?$/.test(tray.type)) want = owners.length === 1 && owners[0] === id ? null : id;
		else if (owners.length) want = '';
		if (want !== null) post({ type: 'menu', id: want });
	}

	/**
	 * Selection changes restyle the canvas in place rather than rebuilding it: a rebuilt canvas
	 * between the two clicks of a double-click would swallow the dblclick.
	 */
	function refreshSelection() {
		const canvas = state.canvas;
		if (!canvas || !canvas.isConnected) { renderStage(); return; }
		const primary = primaryId();
		canvas.querySelectorAll('.hit').forEach((n) => {
			n.classList.remove('selected', 'primary');
			if (state.selection.includes(n.dataset.id)) n.classList.add(n.dataset.id === primary ? 'primary' : 'selected');
		});
		canvas.querySelectorAll('.handle').forEach((n) => n.remove());
		drawHandles(canvas);
		const title = canvas.parentNode && canvas.parentNode.querySelector('.form-title');
		if (title) title.classList.toggle('selected', state.selection.includes(''));
		if (state.leftTab === 'outline') renderOutline();
	}

	function movableSelection() {
		return state.selection.filter((id) => { const it = itemById(id); return it && it.movable; });
	}

	// --- handles and badges -------------------------------------------------------------------------

	function drawHandles(canvas) {
		const id = primaryId();
		const it = itemById(id);
		if (!it || state.selection.length !== 1 || !it.visible || state.locked) return;
		if (it.smartTag && it.kind === 'control') drawSmartTag(canvas, it);
		if (it.container && it.movable && it.kind === 'control') {
			// VS's move glyph: a drag inside a selected container draws a selection rectangle, this moves it.
			const g = el('div', 'handle move-glyph', '✥');
			g.title = T('Drag to move');
			g.style.left = it.x + 'px';
			g.style.top = (it.y >= 16 ? it.y - 15 : it.y + 1) + 'px';
			g.addEventListener('mousedown', (e) => startGlyphMove(e, it));
			canvas.append(g);
		}
		if (!it.resizable) return;
		for (const edge of G.resizeEdges(it.dock)) {
			const h = el('div', 'handle primary');
			const x = edge.includes('w') ? it.x : edge.includes('e') ? it.x + it.w : it.x + it.w / 2;
			const y = edge.includes('n') ? it.y : edge.includes('s') ? it.y + it.h : it.y + it.h / 2;
			h.style.left = x + 'px';
			h.style.top = y + 'px';
			h.style.cursor = edge + '-resize';
			h.addEventListener('mousedown', (e) => startResize(e, it, edge));
			canvas.append(h);
		}
	}

	function drawTabBadges(canvas) {
		for (const it of state.view.items) {
			if (!it.visible || it.kind !== 'control' || it.tabIndex < 0) continue;
			const b = el('div', 'tab-badge', String(it.tabIndex));
			b.style.left = it.x + 'px';
			b.style.top = it.y + 'px';
			b.addEventListener('mousedown', (e) => {
				e.stopPropagation();
				// Click order becomes tab order among the siblings, as VS's Tab Order view.
				apply([{ op: 'setProp', id: it.id, prop: 'TabIndex', value: String(state.tabOrderNext++) }], state.selection);
			});
			canvas.append(b);
		}
	}

	// --- mouse: select, move, drop ------------------------------------------------------------------

	function onCanvasDown(e) {
		if (e.button !== 0 || state.busy || state.tabOrder) return;
		if (e.target.classList.contains('handle') || e.target.classList.contains('form-grip') || e.target.classList.contains('tl-grip')) return;
		const p = canvasPoint(e);
		const hit = G.hitTest(state.view.items, p.x, p.y);
		const additive = e.ctrlKey || e.shiftKey;
		// A SplitContainer's splitter is dragged, as in VS: SplitterDistance follows.
		if (hit && hit.splitter && !additive && !state.locked && G.inside(hit.splitter, p)) { startSplitterDrag(e, hit, p); return; }
		// A drag on the form, or on a container's own background, draws a selection rectangle (VS): on a panel that
		// is selected already (moved by its glyph then), on a part that cannot move (a SplitContainer's panel, a page).
		if (!hit || hit.container && (hit.kind === 'nested' || !hit.movable || (state.selection.length === 1 && state.selection[0] === hit.id))
			&& !(hit.tabs && hit.tabs.some(([x, y, w, h]) => p.x >= x && p.y >= y && p.x < x + w && p.y < y + h))) {
			startLasso(e, p, hit ? hit.id : '', additive);
			return;
		}
		if (!additive && switchTab(hit, p)) { e.preventDefault(); return; }
		if (additive) { select(hit.id, true); return; }
		if (!state.selection.includes(hit.id)) select(hit.id, false);
		if (state.locked) return;
		const ids = movableSelection();
		if (!ids.length || !ids.includes(hit.id)) return;
		// A group moves together; they must share a container (as the canvas can only drop into one).
		const parent = itemById(ids[0]).parent;
		const moving = ids.filter((id) => itemById(id).parent === parent);
		state.drag = { kind: 'move', start: p, ids: moving, anchor: moving.includes(hit.id) ? hit.id : moving[0], moved: false, target: null, dx: 0, dy: 0, table: null, cell: null, flow: null };
		e.preventDefault();
		window.addEventListener('mousemove', onDragMove);
		window.addEventListener('mouseup', onDragUp, { once: true });
	}

	/** The selection rectangle: on release, the container's controls it touches are selected (a click selects the container). */
	function startLasso(e, p, containerId, additive) {
		e.preventDefault();
		const before = state.selection.filter((s) => s !== '');
		const box = el('div', 'lasso');
		let rect = null;
		const move = (ev) => {
			const q = canvasPoint(ev);
			if (!rect && Math.abs(q.x - p.x) + Math.abs(q.y - p.y) < 3) return;
			if (!rect) state.canvas.append(box);
			rect = { x: Math.min(p.x, q.x), y: Math.min(p.y, q.y), w: Math.abs(q.x - p.x), h: Math.abs(q.y - p.y) };
			place(box, rect);
			const ids = G.lassoSelect(state.view.items, containerId, rect);
			state.canvas.querySelectorAll('.hit').forEach((n) => n.classList.toggle('lasso-hit', ids.includes(n.dataset.id)));
			renderStatus(T('{0} controls', ids.length));
		};
		window.addEventListener('mousemove', move);
		window.addEventListener('mouseup', () => {
			window.removeEventListener('mousemove', move);
			box.remove();
			state.canvas.querySelectorAll('.lasso-hit').forEach((n) => n.classList.remove('lasso-hit'));
			if (!rect) { if (!additive) select(containerId, false); return; }
			const ids = G.lassoSelect(state.view.items, containerId, rect);
			if (!ids.length) { if (!additive) select(containerId, false); return; }
			// Ctrl or Shift adds what the rectangle took to what was selected (the first taken becomes primary otherwise).
			selectAll(additive ? before.concat(ids.filter((id) => !before.includes(id))) : ids);
		}, { once: true });
	}

	/** The splitter of a SplitContainer dragged: a bar follows the mouse, and on release SplitterDistance is set. */
	function startSplitterDrag(e, it, p) {
		e.preventDefault();
		if (!(state.selection.length === 1 && state.selection[0] === it.id)) select(it.id, false);
		const [bx, by, bw, bh] = it.splitter;
		const vertical = it.splitterVertical;
		const bar = el('div', 'split-bar');
		let delta = 0;
		const move = (ev) => {
			const q = canvasPoint(ev);
			// Within the container (the host keeps the panels' minimum sizes).
			delta = vertical
				? Math.max(it.x - bx, Math.min(it.x + it.w - bw - bx, q.x - p.x))
				: Math.max(it.y - by, Math.min(it.y + it.h - bh - by, q.y - p.y));
			if (!bar.isConnected) state.canvas.append(bar);
			place(bar, vertical ? { x: bx + delta, y: by, w: bw, h: bh } : { x: bx, y: by + delta, w: bw, h: bh });
			renderStatus(`${it.id}: SplitterDistance ${(vertical ? bx - it.clientX : by - it.clientY) + delta}`);
		};
		window.addEventListener('mousemove', move);
		window.addEventListener('mouseup', () => {
			window.removeEventListener('mousemove', move);
			bar.remove();
			if (!delta) return;
			const distance = (vertical ? bx - it.clientX : by - it.clientY) + delta;
			apply([{ op: 'setProp', id: it.id, prop: 'SplitterDistance', value: String(distance) }], [it.id]);
		}, { once: true });
	}

	/** Moving a selected container: by the glyph at its top left, as a drag inside it draws a selection rectangle. */
	function startGlyphMove(e, it) {
		if (e.button !== 0 || state.busy || state.locked) return;
		e.stopPropagation();
		e.preventDefault();
		const p = canvasPoint(e);
		state.drag = { kind: 'move', start: p, ids: [it.id], anchor: it.id, moved: false, target: null, dx: 0, dy: 0, table: null, cell: null, flow: null };
		window.addEventListener('mousemove', onDragMove);
		window.addEventListener('mouseup', onDragUp, { once: true });
	}

	/**
	 * A click on a tab header of a TabControl brings that page to the front, as in VS: the TabControl is
	 * selected and its SelectedIndex written, so the controls of each page can be laid out in turn.
	 */
	function switchTab(hit, p) {
		if (!hit.tabs) return false;
		const i = hit.tabs.findIndex(([x, y, w, h]) => p.x >= x && p.y >= y && p.x < x + w && p.y < y + h);
		if (i < 0 || i === hit.selectedIndex) return false;
		state.selection = [hit.id];
		refreshSelection();
		apply([{ op: 'setProp', id: hit.id, prop: 'SelectedIndex', value: String(i) }], [hit.id]);
		return true;
	}

	function containerRect(parentId) {
		const v = state.view;
		if (!parentId) return { x: 0, y: 0, w: v.width, h: v.height, padding: [0, 0, 0, 0] };
		const p = itemById(parentId);
		return { x: p.clientX, y: p.clientY, w: p.w - (p.clientX - p.x), h: p.h - (p.clientY - p.y), padding: p.padding };
	}

	function onDragMove(e) {
		const d = state.drag;
		const p = canvasPoint(e);
		let dx = p.x - d.start.x, dy = p.y - d.start.y;
		if (!d.moved && Math.abs(dx) + Math.abs(dy) < 3) return;
		d.moved = true;
		const items = d.ids.map(itemById);
		const group = G.union(items);
		group.margin = items.length === 1 ? items[0].margin : [3, 3, 3, 3];
		const strips = items.every((i) => i.strip);
		const parentId = items[0].parent;
		// Over a ToolStripPanel, what is not a strip cannot go in: it stays where it is.
		const target = !strips && G.stripsPanelAt(state.view.items, p.x, p.y) ? itemById(parentId) : G.dropTarget(state.view.items, p.x, p.y, new Set(d.ids), strips);
		const targetId = target ? target.id : '';
		if (target && target.table) {
			// In a table the drop is a cell, not a position: the one under the mouse.
			const cell = G.cellAt(target.table, p.x, p.y);
			d.table = target.id;
			d.cell = cell;
			d.target = targetId !== parentId ? targetId : null;
			const shift = cellShift(d, target);
			const ghosts = shift
				? items.map((i) => G.cellRect(target.table, i.cell[0] + shift.column, i.cell[1] + shift.row, i.cell[2], i.cell[3]))
				: [G.cellRect(target.table, cell.column, cell.row)];
			drawDragFeedback(ghosts, [], d.target !== null ? target : null);
			showCellTarget(G.cellRect(target.table, cell.column, cell.row));
			renderStatus(`${items.length > 1 ? T('{0} controls', items.length) : items[0].id}: ${T('column {0}, row {1}', cell.column, cell.row)}`);
			return;
		}
		d.table = null;
		showCellTarget(null);
		if (target && target.flow) {
			// In a flow the drop is a place in its order: where the mark is.
			const drop = flowDrop(target, p, new Set(d.ids));
			d.flow = { id: target.id, index: drop.index, order: drop.order };
			d.target = targetId !== parentId ? targetId : null;
			drawDragFeedback(items.map((i) => ({ x: i.x + dx, y: i.y + dy, w: i.w, h: i.h })), [], d.target !== null ? target : null);
			showFlowBar(drop.bar);
			renderStatus(`${items.length > 1 ? T('{0} controls', items.length) : items[0].id}: ${T('position {0} in {1}', drop.index + 1, target.id)}`);
			return;
		}
		d.flow = null;
		showFlowBar(null);
		// Over a ToolStripPanel the pointer picks the row (and the strip keeps its place along it): see onDragUp.
		d.strips = target && target.strips ? target : null;
		d.pointer = p;
		const others = state.view.items.filter((i) => i.visible && i.kind === 'control' && i.parent === targetId && !d.ids.includes(i.id));
		const snapOn = !e.altKey && state.snap;
		const moved = { x: group.x + dx, y: group.y + dy, w: group.w, h: group.h, margin: group.margin };
		const snapped = G.snapMove(moved, others, containerRect(targetId), snapOn ? G.SNAP : 0);
		d.dx = snapped.rect.x - group.x;
		d.dy = snapped.rect.y - group.y;
		d.target = targetId !== parentId ? targetId : null;
		drawDragFeedback(items.map((i) => ({ x: i.x + d.dx, y: i.y + d.dy, w: i.w, h: i.h })), snapped.guides, target && d.target !== null ? target : null);
		renderStatus(`${items.length > 1 ? T('{0} controls', items.length) : items[0].id}: ${items[0].left + d.dx}, ${items[0].top + d.dy}`);
	}

	function drawDragFeedback(rects, guides, dropTarget) {
		const canvas = state.canvas;
		canvas.querySelectorAll('.ghost, .guide, .handle').forEach((n) => n.remove());
		canvas.querySelectorAll('.drop-target').forEach((n) => n.classList.remove('drop-target'));
		for (const r of rects) { const g = el('div', 'ghost'); place(g, r); canvas.append(g); }
		for (const l of guides) {
			const g = el('div', 'guide ' + l.axis + ' ' + l.kind);
			if (l.axis === 'x') { g.style.left = l.pos + 'px'; g.style.top = l.from + 'px'; g.style.height = (l.to - l.from) + 'px'; }
			else { g.style.top = l.pos + 'px'; g.style.left = l.from + 'px'; g.style.width = (l.to - l.from) + 'px'; }
			canvas.append(g);
		}
		if (dropTarget) { const n = canvas.querySelector(`.hit[data-id="${CSS.escape(dropTarget.id)}"]`); if (n) n.classList.add('drop-target'); }
	}

	/**
	 * How far, in cells, a group moving inside its own table goes: from the cell the grabbed control is in to
	 * the cell under the mouse (null when the controls come from elsewhere - they go to that one cell).
	 */
	function cellShift(d, table) {
		const anchor = itemById(d.anchor);
		if (!anchor || !anchor.cell || d.ids.some((id) => itemById(id).parent !== table.id)) return null;
		return { column: d.cell.column - anchor.cell[0], row: d.cell.row - anchor.cell[1] };
	}

	function onDragUp() {
		window.removeEventListener('mousemove', onDragMove);
		const d = state.drag;
		state.drag = null;
		if (!d || !d.moved) return; // a plain click: nothing was drawn, keep the canvas (a double-click needs it)
		if (d.flow) {
			// The new order of the flow: the moved controls (in their order) at the mark.
			const flow = itemById(d.flow.id);
			const moving = d.ids.slice().sort((a, b) => (itemById(a).parent === flow.id && itemById(b).parent === flow.id ? itemById(a).flowIndex - itemById(b).flowIndex : 0));
			const order = d.flow.order.slice(0, d.flow.index).concat(moving, d.flow.order.slice(d.flow.index));
			const ops = moving.filter((id) => itemById(id).parent !== flow.id).map((id) => ({ op: 'setParent', id, parent: flow.id }));
			if (!ops.length && order.join('\n') === flowChildren(flow, null).map((k) => k.id).join('\n')) { renderStage(); return; }
			ops.push({ op: 'reorder', id: flow.id, ids: order });
			apply(ops, state.selection);
			return;
		}
		if (d.table) {
			const table = itemById(d.table);
			const shift = cellShift(d, table);
			const ops = [];
			for (const id of d.ids) {
				const it = itemById(id);
				if (shift) {
					const column = Math.max(0, it.cell[0] + shift.column), row = Math.max(0, it.cell[1] + shift.row);
					if (column !== it.cell[0] || row !== it.cell[1]) ops.push({ op: 'setCell', id, column, row });
				} else if (it.parent === d.table) {
					ops.push({ op: 'setCell', id, column: d.cell.column, row: d.cell.row });
				} else {
					ops.push({ op: 'setParent', id, parent: d.table, column: d.cell.column, row: d.cell.row });
				}
			}
			// The grabbed control first: it gets the cell under the mouse, the rest the ones around it.
			ops.sort((a, b) => (a.id === d.anchor ? -1 : b.id === d.anchor ? 1 : 0));
			if (!ops.length) { renderStage(); return; }
			apply(ops, state.selection);
			return;
		}
		if (d.strips && (d.dx !== 0 || d.dy !== 0 || d.target !== null)) {
			// Into a ToolStripPanel: along the row where the strip was let go, across it where the pointer is - so
			// a strip can be dropped onto the band past the last row to start a new one.
			const panel = d.strips, c = containerRect(panel.id), vertical = panel.dock === 'Left' || panel.dock === 'Right';
			apply(d.ids.map((id) => {
				const it = itemById(id);
				const x = vertical ? d.pointer.x - c.x : it.x + d.dx - c.x;
				const y = vertical ? it.y + d.dy - c.y : d.pointer.y - c.y;
				return it.parent === panel.id ? { op: 'setBounds', id, x, y } : { op: 'setParent', id, parent: panel.id, x, y };
			}), state.selection);
			return;
		}
		if (d.dx === 0 && d.dy === 0 && d.target === null) { renderStage(); return; }
		const ops = [];
		for (const id of d.ids) {
			const it = itemById(id);
			if (d.target !== null) {
				const c = containerRect(d.target);
				ops.push({ op: 'setParent', id, parent: d.target, x: it.x + d.dx - c.x, y: it.y + d.dy - c.y });
			} else {
				ops.push({ op: 'setBounds', id, x: it.left + d.dx, y: it.top + d.dy });
			}
		}
		apply(ops, state.selection);
	}

	function onToolboxDrop({ type, strip }, p) {
		if (!strip && G.stripsPanelAt(state.view.items, p.x, p.y)) { toast(T('A ToolStripPanel takes tool strips only.'), 'info'); return; }
		const target = G.dropTarget(state.view.items, p.x, p.y, new Set(), strip);
		const c = containerRect(target ? target.id : '');
		state.selectNew = new Set(allIds());
		if (target && target.table) {
			const cell = G.cellAt(target.table, p.x, p.y);
			apply([{ op: 'add', type, parent: target.id, column: cell.column, row: cell.row }]);
			return;
		}
		if (target && target.flow) {
			apply([{ op: 'add', type, parent: target.id, index: flowDrop(target, p, null).index }]);
			return;
		}
		apply([{ op: 'add', type, parent: target ? target.id : '', x: Math.max(0, p.x - c.x), y: Math.max(0, p.y - c.y) }]);
	}

	/** Double-click: wire the component's default event (Click, Load, CheckedChanged…) and go to it, as VS does. */
	function onCanvasDoubleClick(e) {
		const p = canvasPoint(e);
		const hit = G.hitTest(state.view.items, p.x, p.y);
		wireDefaultEvent(hit ? hit.id : '');
	}

	function wireDefaultEvent(id) {
		state.pendingDefaultEvent = id;
		post({ type: 'events', id });
	}

	// --- resizing -----------------------------------------------------------------------------------

	function startResize(e, it, edges) {
		if (e.button !== 0 || state.busy || state.locked) return;
		e.stopPropagation();
		e.preventDefault();
		state.drag = { kind: 'resize', item: it, edges, start: canvasPoint(e), rect: { x: it.x, y: it.y, w: it.w, h: it.h, margin: it.margin } };
		window.addEventListener('mousemove', onResizeMove);
		window.addEventListener('mouseup', onResizeUp, { once: true });
	}

	function onResizeMove(e) {
		const d = state.drag;
		const p = canvasPoint(e);
		const raw = G.resize({ x: d.item.x, y: d.item.y, w: d.item.w, h: d.item.h, margin: d.item.margin }, d.edges, p.x - d.start.x, p.y - d.start.y);
		const others = state.view.items.filter((i) => i.visible && i.kind === 'control' && i.parent === d.item.parent && i.id !== d.item.id);
		const snapped = G.snapResize(raw, d.edges, others, containerRect(d.item.parent), e.altKey || !state.snap ? 0 : G.SNAP);
		d.rect = snapped.rect;
		drawDragFeedback([d.rect], snapped.guides, null);
		renderStatus(`${d.item.id}: ${d.rect.w} × ${d.rect.h}`);
	}

	function onResizeUp() {
		window.removeEventListener('mousemove', onResizeMove);
		const d = state.drag;
		state.drag = null;
		const it = d.item, r = d.rect;
		if (r.x === it.x && r.y === it.y && r.w === it.w && r.h === it.h) { renderStage(); return; }
		apply([{ op: 'setBounds', id: it.id, x: it.left + (r.x - it.x), y: it.top + (r.y - it.y), w: r.w, h: r.h }], state.selection);
	}

	function startFormResize(e, edge) {
		if (e.button !== 0 || state.busy || state.locked) return;
		e.stopPropagation();
		e.preventDefault();
		const v = state.view;
		state.drag = { kind: 'form', edge, start: canvasPoint(e), w: v.width, h: v.height };
		const move = (ev) => {
			const p = canvasPoint(ev);
			const d = state.drag;
			d.w = edge === 's' ? v.width : Math.max(40, v.width + p.x - d.start.x);
			d.h = edge === 'e' ? v.height : Math.max(20, v.height + p.y - d.start.y);
			const canvas = state.canvas;
			canvas.querySelectorAll('.ghost').forEach((n) => n.remove());
			const g = el('div', 'ghost');
			place(g, { x: 0, y: 0, w: d.w, h: d.h });
			canvas.append(g);
			renderStatus(`${v.className}: ${d.w} × ${d.h}`);
		};
		window.addEventListener('mousemove', move);
		window.addEventListener('mouseup', () => {
			window.removeEventListener('mousemove', move);
			const d = state.drag;
			state.drag = null;
			if (d.w === v.width && d.h === v.height) { renderStage(); return; }
			apply([{ op: 'setForm', w: d.w, h: d.h }], state.selection);
		}, { once: true });
	}

	// --- keyboard -----------------------------------------------------------------------------------

	function isTyping(t) { return t && (t.tagName === 'INPUT' || t.tagName === 'SELECT' || t.tagName === 'TEXTAREA'); }

	document.addEventListener('keydown', (e) => {
		if (isTyping(e.target) || !state.view) return;
		const ctrl = e.ctrlKey || e.metaKey;
		if (ctrl && e.key.toLowerCase() === 'z' && !e.shiftKey) { post({ type: 'undo' }); e.preventDefault(); return; }
		if (ctrl && (e.key.toLowerCase() === 'y' || (e.key.toLowerCase() === 'z' && e.shiftKey))) { post({ type: 'redo' }); e.preventDefault(); return; }
		if (e.key === 'F7') { post({ type: 'viewCode' }); e.preventDefault(); return; }
		if (state.busy) return;
		if (ctrl && !e.shiftKey && !e.altKey && ['c', 'x', 'v', 'd'].includes(e.key.toLowerCase())) {
			const key = e.key.toLowerCase();
			// VS Code may answer the same keys with a copy/paste of its own into the webview: that event is ours already.
			state.clipKey = Date.now();
			if (key === 'c') copySelection();
			else if (key === 'x') cutSelection();
			else if (key === 'v') pasteClipboard();
			else duplicateSelection();
			e.preventDefault();
			return;
		}
		if (e.key === 'Delete') {
			deleteSelection();
			e.preventDefault();
			return;
		}
		if (e.key === 'Escape') {
			// Up one level, as in VS: the container of the selection, then the form.
			const it = itemById(primaryId());
			select(it ? it.parent : '', false);
			e.preventDefault();
			return;
		}
		const arrows = { ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1] };
		if (arrows[e.key] && !state.locked) {
			const [ax, ay] = arrows[e.key];
			const step = ctrl ? 8 : 1;
			const ops = [];
			if (e.shiftKey) {
				const it = itemById(primaryId());
				if (it && it.resizable) ops.push({ op: 'setBounds', id: it.id, w: Math.max(1, it.w + ax * step), h: Math.max(1, it.h + ay * step) });
			} else {
				const only = movableSelection().length === 1 ? itemById(movableSelection()[0]) : null;
				if (only && only.flowIndex !== undefined && only.flowIndex !== null) {
					// In a flow the arrows move a control back or forth in the order.
					const order = flowChildren(itemById(only.parent), null).map((k) => k.id);
					const i = order.indexOf(only.id), j = i + (ax + ay);
					if (j >= 0 && j < order.length) {
						[order[i], order[j]] = [order[j], order[i]];
						ops.push({ op: 'reorder', id: only.parent, ids: order });
					}
				}
				else for (const id of movableSelection()) {
					const it = itemById(id);
					if (it.flowIndex !== undefined && it.flowIndex !== null) continue;
					// In a table the arrows go from cell to cell.
					if (it.cell) { if (it.cell[0] + ax >= 0 && it.cell[1] + ay >= 0) ops.push({ op: 'setCell', id, column: it.cell[0] + ax, row: it.cell[1] + ay }); }
					else ops.push({ op: 'setBounds', id, x: it.left + ax * step, y: it.top + ay * step });
				}
			}
			apply(ops, state.selection);
			e.preventDefault();
		}
	});

	// Copy and paste that reach the page as events (VS Code's own Edit menu), not as keys we have handled.
	for (const [type, fn] of [['copy', copySelection], ['cut', cutSelection], ['paste', pasteClipboard]]) {
		document.addEventListener(type, (e) => {
			if (isTyping(e.target) || !state.view || Date.now() - (state.clipKey || 0) < 500) return;
			e.preventDefault();
			fn();
		});
	}

	// --- context menu -----------------------------------------------------------------------------------

	function closeMenu() {
		document.querySelectorAll('.ctx-menu').forEach((n) => n.remove());
	}

	/** The right-click menu of the canvas and the tray, as the Visual Studio designer's. */
	function showContextMenu(e, point) {
		closeMenu();
		const ids = clipIds();
		const movable = movableSelection().length > 0;
		const parent = parentOfSelection();
		const menu = el('div', 'ctx-menu');
		const item = (label, keys, fn, enabled = true) => {
			const row = el('div', 'ctx-item' + (enabled ? '' : ' disabled'));
			row.append(el('span', 'ctx-label', label), el('span', 'ctx-keys', keys || ''));
			if (enabled) row.addEventListener('mousedown', (ev) => { ev.preventDefault(); ev.stopPropagation(); closeMenu(); fn(); });
			menu.append(row);
		};
		const sep = () => menu.append(el('div', 'ctx-sep'));
		item(T('View Code'), 'F7', () => post({ type: 'viewCode' }));
		if (state.selection.length === 1 && state.selection[0] === '' && /Form$/.test(state.view ? state.view.rootType : ''))
			item(T('Set as Startup Form'), '', () => post({ type: 'setStartup' }));
		sep();
		item(T('Cut'), 'Ctrl+X', cutSelection, ids.length > 0);
		item(T('Copy'), 'Ctrl+C', copySelection, ids.length > 0);
		item(T('Paste'), 'Ctrl+V', pasteClipboard);
		item(T('Duplicate'), 'Ctrl+D', duplicateSelection, ids.length > 0);
		item(T('Delete'), 'Del', deleteSelection, ids.length > 0);
		sep();
		item(T('Bring to Front'), '', () => zorder('bringToFront'), movable && !state.locked);
		item(T('Send to Back'), '', () => zorder('sendToBack'), movable && !state.locked);
		sep();
		tableMenu(item, sep, point);
		stripMenu(item, sep);
		item(state.locked ? T('Unlock Controls') : T('Lock Controls'), '', toggleLock);
		if (state.selection.length === 1 && state.selection[0] !== '')
			item(T('Select \'{0}\'', parent || (state.view ? state.view.className : '')), 'Esc', () => select(parent, false));
		sep();
		item(T('Properties'), '', () => {
			state.tab = 'properties';
			remember();
			renderInspector();
			requestInspector();
			const search = document.querySelector('.insp-search');
			if (search) search.focus();
		});
		document.body.append(menu);
		// Inside the window, however near its edge the click was.
		const w = menu.offsetWidth, h = menu.offsetHeight;
		menu.style.left = Math.max(0, Math.min(e.clientX, window.innerWidth - w - 2)) + 'px';
		menu.style.top = Math.max(0, Math.min(e.clientY, window.innerHeight - h - 2)) + 'px';
	}

	/**
	 * Inside a table (on it, or on a control in it), the commands of VS's TableLayoutPanel designer for the
	 * column and row under the mouse: insert one before or after, delete it, and the column and row styles.
	 */
	function tableMenu(item, sep, point) {
		const hit = point && G.hitTest(state.view.items, point.x, point.y);
		if (!hit) return;
		const table = hit.table ? hit : hit.cell ? itemById(hit.parent) : null;
		if (!table || !table.table) return;
		const cell = hit.table ? G.cellAt(table.table, point.x, point.y) : { column: hit.cell[0], row: hit.cell[1] };
		const can = !state.locked;
		const run = (op) => apply([op], state.selection);
		item(T('Insert Column Left'), '', () => run(tracksOp(table, true, cell.column, true)), can);
		item(T('Insert Column Right'), '', () => run(tracksOp(table, true, cell.column + 1, true)), can);
		item(T('Delete Column {0}', cell.column + 1), '', () => run(tracksOp(table, true, cell.column, false)), can && table.table.columns.length > 1);
		item(T('Insert Row Above'), '', () => run(tracksOp(table, false, cell.row, true)), can);
		item(T('Insert Row Below'), '', () => run(tracksOp(table, false, cell.row + 1, true)), can);
		item(T('Delete Row {0}', cell.row + 1), '', () => run(tracksOp(table, false, cell.row, false)), can && table.table.rows.length > 1);
		item(T('Edit Columns and Rows…'), '', () => openPropertyEditor(table.id, 'Columns'));
		sep();
	}

	/** A strip, a menu or a menu item selected: its items' editor from the menu, as VS's Edit Items… verb. */
	function stripMenu(item, sep) {
		if (state.selection.length !== 1) return;
		const id = state.selection[0];
		const type = (itemById(id) || trayById(id) || {}).type || '';
		const open = (name) => () => openPropertyEditor(id, name);
		if (/\.(MenuStrip|ToolStrip|StatusStrip|ContextMenuStrip|BindingNavigator)$/.test(type)) { item(T('Edit Items…'), '', open('Items')); sep(); }
		else if (/\.ToolStrip(MenuItem|DropDownButton|SplitButton)$/.test(type)) { item(T('Edit DropDownItems…'), '', open('DropDownItems')); sep(); }
	}

	/** Right-click selects what is under the mouse (unless it is already part of the selection), then shows the menu. */
	function onContextMenu(e, id, point) {
		e.preventDefault();
		e.stopPropagation();
		if (state.busy || state.drag) return;
		if (!state.selection.includes(id)) select(id, false);
		showContextMenu(e, point);
	}

	document.addEventListener('mousedown', (e) => { if (!e.target.closest || !e.target.closest('.ctx-menu')) closeMenu(); });
	document.addEventListener('keydown', (e) => { if (e.key === 'Escape' && document.querySelector('.ctx-menu')) { closeMenu(); e.stopImmediatePropagation(); } }, true);
	window.addEventListener('blur', closeMenu);
	document.addEventListener('wheel', closeMenu, { passive: true });

	// --- tray ---------------------------------------------------------------------------------------

	function renderTray() {
		const tray = $('tray');
		tray.textContent = '';
		if (!state.view) return;
		if (state.view.tray.length === 0) {
			tray.append(el('span', 'tray-hint', T('Components such as timers and tooltips appear here.')));
			return;
		}
		for (const t of state.view.tray) {
			const n = el('div', 'tray-item' + (state.selection.includes(t.id) ? ' selected' : ''), `${t.id} : ${shortType(t.type)}`);
			n.addEventListener('mousedown', (e) => select(t.id, e.ctrlKey || e.shiftKey));
			n.addEventListener('dblclick', () => wireDefaultEvent(t.id));
			n.addEventListener('contextmenu', (e) => onContextMenu(e, t.id));
			tray.append(n);
		}
	}

	// --- inspector: properties and events -------------------------------------------------------------

	/**
	 * What a rebuild of the inspector must not lose: the scroll position, the field with the focus
	 * (and what is typed in it, not yet committed) - as long as it shows the same component and tab.
	 */
	function inspectorSnapshot() {
		const box = $('inspector');
		const body = box.querySelector('.insp-body');
		const snap = { key: box.dataset.key, scroll: body ? body.scrollTop : 0, focus: null };
		const a = document.activeElement;
		if (a && box.contains(a)) {
			const row = a.closest('[data-prop]');
			const flags = a.closest('[data-flags-of]');
			snap.focus = {
				prop: row ? row.dataset.prop : null,
				flags: flags ? flags.dataset.flagsOf : null,
				search: a.classList.contains('insp-search'),
				check: a.type === 'checkbox' ? a.value : null,
				tag: a.tagName,
				value: a.tagName === 'INPUT' && a.value !== a.defaultValue ? a.value : null,
				start: a.selectionStart,
				end: a.selectionEnd,
			};
		}
		return snap;
	}

	function restoreInspector(snap) {
		const box = $('inspector');
		if (snap.key !== box.dataset.key) return;
		const body = box.querySelector('.insp-body');
		if (body) body.scrollTop = snap.scroll;
		const f = snap.focus;
		if (!f) return;
		let target = null;
		if (f.search) target = box.querySelector('.insp-search');
		else if (f.flags !== null) {
			const panel = [...box.querySelectorAll('[data-flags-of]')].find((n) => n.dataset.flagsOf === f.flags);
			target = panel && [...panel.querySelectorAll('input')].find((n) => n.value === f.check);
		} else if (f.prop !== null) {
			const row = [...box.querySelectorAll('[data-prop]')].find((n) => n.dataset.prop === f.prop);
			target = row && row.querySelector(f.tag.toLowerCase());
		}
		if (!target || target.disabled) return;
		if (f.value !== null && !target.readOnly) target.value = f.value;
		target.focus({ preventScroll: true });
		if (f.start !== null && f.start !== undefined && typeof target.setSelectionRange === 'function') {
			try { target.setSelectionRange(f.start, f.end); } catch { /* not a text field */ }
		}
	}

	// Commands may come from the canvas while Events is active, or while the property list is
	// filtered. Wait for the selected component's own rows before looking up its edit button.
	function openPropertyEditor(id, name) {
		if (hiddenPanes.has('inspector')) togglePane('inspector');
		interaction.prepareEditor(state, id, name);
		remember();
		select(id, false);
	}

	function renderInspector() {
		const snap = inspectorSnapshot();
		const box = $('inspector');
		// Removing a focused field makes the browser report its unfinished text as a change: not a commit.
		state.rebuilding = true;
		try { box.textContent = ''; } finally { state.rebuilding = false; }
		if (!state.view || state.parseError) { delete box.dataset.key; return; }
		const id = primaryId();
		const data = state.tab === 'events' ? state.events : state.props;
		box.dataset.key = data ? state.tab + '\n' + id : '';
		const it = itemById(id), tr = trayById(id);
		const head = el('div', 'insp-head');
		head.append(el('div', 'target', id === '' ? state.view.className : id));
		head.append(el('div', 'target-type', id === '' ? state.view.rootType : (it || tr) ? (it || tr).type : ''));
		box.append(head);

		if (state.selection.length > 1) box.append(alignBar());

		const tabs = el('div', 'insp-tabs');
		for (const [key, label] of [['properties', T('Properties')], ['events', T('Events')]]) {
			const b = el('button', state.tab === key ? 'on' : '', label);
			b.addEventListener('click', () => { state.pendingEditor = null; state.tab = key; remember(); renderInspector(); requestInspector(); });
			tabs.append(b);
		}
		box.append(tabs);

		const tools = el('div', 'insp-tools');
		const search = el('input', 'insp-search');
		search.placeholder = T('Search');
		search.value = state.inspectorFilter || '';
		search.addEventListener('input', () => { state.inspectorFilter = search.value.toLowerCase(); renderRows(body); });
		tools.append(search);
		box.append(tools);

		const body = el('div', 'insp-body');
		box.append(body);
		const help = el('div', 'insp-help');
		help.id = 'help';
		box.append(help);
		renderRows(body);
		restoreInspector(snap);
		const editor = interaction.takeEditor(state, id);
		if (editor) {
			const button = body.querySelector(`.row[data-prop="${CSS.escape(editor)}"] button.mini`);
			if (button) {
				const group = button.closest('.cat.collapsed');
				if (group) group.querySelector('.cat-head').click();
				button.scrollIntoView({ block: 'center' });
				button.click();
			}
		}
	}

	function renderRows(body) {
		body.textContent = '';
		const data = state.tab === 'events' ? state.events : state.props;
		if (!data) { body.append(el('div', 'row', T('Loading…'))); return; }
		const filter = state.inspectorFilter || '';
		const byCat = new Map();
		for (const r of data.rows) {
			if (filter && !(r.label || r.name).toLowerCase().includes(filter)) continue;
			if (!byCat.has(r.category)) byCat.set(r.category, []);
			byCat.get(r.category).push(r);
		}
		for (const [cat, rows] of byCat) {
			const c = el('div', 'cat' + (state.collapsed.has(cat) && !filter ? ' collapsed' : ''));
			const h = el('div', 'cat-head', T(cat));
			h.addEventListener('click', () => {
				if (state.collapsed.has(cat)) state.collapsed.delete(cat); else state.collapsed.add(cat);
				remember();
				c.classList.toggle('collapsed');
			});
			const list = el('div', 'rows');
			for (const r of rows) {
				const row = state.tab === 'events' ? eventRow(data.id, r) : propertyRow(data.id, r);
				row.dataset.prop = r.name;
				list.append(row);
				if (row.extra) list.append(row.extra);
			}
			c.append(h, list);
			body.append(c);
		}
	}

	function showHelp(name, text) {
		const help = $('help');
		if (!help) return;
		help.textContent = '';
		help.append(el('b', '', name), el('span', '', text || ''));
	}

	function propertyRow(id, r) {
		const row = el('div', 'row');
		const name = el('div', 'name' + (r.modified ? ' modified' : ''), r.label || r.name);
		name.title = L[r.description] || r.description;
		const value = el('div', 'value');
		row.append(name, value);
		row.addEventListener('mouseenter', () => showHelp(r.label || r.name, name.title));
		const commit = (v) => {
			if (v === r.value) return;
			// A renamed component stays selected under its new name.
			const select = r.name === 'Name' ? state.selection.map((s) => (s === id ? v.trim() : s)) : state.selection;
			apply([{ op: 'setProp', id, prop: r.name, value: v }], select);
		};

		// VS's visual editors: Anchor (four bars around a box), Dock (the six places), a color picker, a font picker.
		const visual = r.type === 'AnchorStyles' && r.editor === 'flags' ? anchorEditor
			: r.type === 'DockStyle' && r.editor === 'enum' ? dockEditor
			: r.editor === 'imageChoice' ? imageChoiceEditor
			: r.editor === 'color' ? colorEditor
			: r.editor === 'font' ? fontEditor
			: null;
		if (visual) {
			if (r.swatches) state.swatches = r.swatches;
			const input = textInput(r.value, commit);
			if (r.editor === 'color') {
				const sw = el('span', 'swatch');
				sw.style.background = cssColor(r.value);
				value.append(sw);
			}
			if (r.editor === 'imageChoice') {
				if (r.preview) value.append(imageThumb(r.preview));
				if (r.type === 'String') input.placeholder = T('(none)');
			}
			if (r.editor === 'enum') input.readOnly = true;
			const more = el('button', 'mini', '▾');
			more.title = T('Choose');
			more.setAttribute('aria-label', T('Choose') + ' ' + r.name);
			const panel = el('div', 'picker');
			panel.dataset.pickerOf = r.name;
			// Open stays open across the edits made in it (Top, then Right), as the flags list does.
			const open = state.openFlags;
			if (open.id !== id) { open.id = id; open.names = new Set(); }
			panel.style.display = open.names.has(r.name) ? '' : 'none';
			more.classList.toggle('on', open.names.has(r.name));
			more.setAttribute('aria-expanded', String(open.names.has(r.name)));
			const toggle = (show) => {
				panel.style.display = show ? '' : 'none';
				more.classList.toggle('on', show);
				more.setAttribute('aria-expanded', String(show));
				if (show) open.names.add(r.name); else open.names.delete(r.name);
			};
			more.addEventListener('click', () => toggle(panel.style.display === 'none'));
			visual(panel, r, r.editor === 'imageChoice' ? (v) => { toggle(false); commit(v); } : commit);
			if (r.editor === 'imageChoice') {
				input.addEventListener('keydown', (event) => {
					if (event.key !== 'F4' && !(event.key === 'ArrowDown' && event.altKey)) return;
					event.preventDefault();
					event.stopPropagation();
					toggle(true);
					(panel.querySelector('.on') || panel.querySelector('button'))?.focus();
				});
				panel.addEventListener('keydown', (event) => {
					if (event.key === 'Escape') {
						event.preventDefault();
						event.stopPropagation();
						toggle(false);
						input.focus();
					}
				});
			}
			value.append(input, more);
			row.extra = panel;
			addReset(value, id, r);
			return row;
		}

		switch (r.editor) {
			case 'bool':
			case 'enum':
			case 'component': {
				if (r.name === 'Language' && r.type === 'CultureInfo') {
					value.append(languagePicker(r.options, r.value, commit));
					break;
				}
				const s = el('select');
				const options = r.editor === 'bool' ? ['True', 'False'] : r.options || [];
				for (const o of options) { const opt = el('option', '', optionLabel(o)); opt.value = o; s.append(opt); }
				s.value = r.value ?? '';
				s.addEventListener('change', () => commit(s.value));
				value.append(s);
				break;
			}
			case 'cursor': {
				if (r.preview) {
					const thumb = el('img', 'thumb');
					thumb.src = 'data:image/png;base64,' + r.preview;
					thumb.alt = '';
					value.append(thumb);
				}
				const s = el('select');
				if (r.preview) {
					const custom = el('option', '', T('Custom cursor'));
					custom.value = '';
					custom.disabled = true;
					s.append(custom);
				}
				for (const name of r.options || []) { const opt = el('option', '', optionLabel(name)); opt.value = name; s.append(opt); }
				s.value = r.value ?? '';
				s.addEventListener('change', () => commit(s.value));
				const pick = el('button', 'mini', '…');
				pick.title = T('Choose a cursor (.cur)…');
				pick.addEventListener('click', () => pickFiles(false, false, true).then((paths) => {
					if (paths.length) apply([{ op: 'setImage', id, prop: r.name, value: paths[0] }], state.selection);
				}));
				value.append(s, pick);
				break;
			}
			case 'shortcut':
				shortcutEditor(value, r, commit);
				break;
			case 'flags': {
				const input = textInput(r.value, commit);
				const more = el('button', 'mini', '▾');
				more.title = T('Choose flags');
				const panel = el('div', 'flags');
				panel.dataset.flagsOf = r.name;
				// Open stays open across the edits made in it: Top, then Left, then Right, without reopening.
				const open = state.openFlags;
				if (open.id !== id) { open.id = id; open.names = new Set(); }
				panel.style.display = open.names.has(r.name) ? '' : 'none';
				more.classList.toggle('on', open.names.has(r.name));
				const set = new Set((r.value || '').split(',').map((s) => s.trim()).filter(Boolean));
				for (const o of r.options || []) {
					const label = el('label');
					const cb = el('input');
					cb.type = 'checkbox';
					cb.value = o;
					cb.checked = set.has(o);
					cb.addEventListener('change', () => {
						if (cb.checked) set.add(o); else set.delete(o);
						const list = (r.options || []).filter((x) => set.has(x) && (x !== 'None' || set.size === 1));
						commit(list.length ? list.join(', ') : (r.options || []).includes('None') ? 'None' : '0');
					});
					label.append(cb, document.createTextNode(' ' + o));
					panel.append(label);
				}
				more.addEventListener('click', () => {
					const show = panel.style.display === 'none';
					panel.style.display = show ? '' : 'none';
					more.classList.toggle('on', show);
					if (show) open.names.add(r.name); else open.names.delete(r.name);
				});
				value.append(input, more);
				row.extra = panel;
				break;
			}
			case 'collection': {
				const input = textInput(T('({0} items)', (r.items || []).length), () => undefined);
				input.readOnly = true;
				const edit = el('button', 'mini', '…');
				edit.title = T('Edit items, one per line');
				edit.addEventListener('click', () => editCollection(id, r, row));
				value.append(input, edit);
				break;
			}
			case 'styles': {
				const input = textInput(r.name === 'Columns' ? T('Columns: {0}', (r.items || []).length) : T('Rows: {0}', (r.items || []).length), () => undefined);
				input.readOnly = true;
				const edit = el('button', 'mini', '…');
				edit.title = T('Edit the columns and rows: size type and size of each');
				edit.addEventListener('click', () => editStyles(id, r, row));
				value.append(input, edit);
				break;
			}
			case 'image': {
				// A picture: its thumbnail, "…" to pick a file (kept in the form's .resx), "✕" to clear it.
				if (r.preview) {
					const thumb = el('img', 'thumb');
					thumb.src = 'data:image/png;base64,' + r.preview;
					thumb.alt = '';
					value.append(thumb);
				}
				const input = textInput(r.value === '(none)' ? T('(none)') : r.value, () => undefined);
				input.readOnly = true;
				const pick = el('button', 'mini', '…');
				pick.title = r.type === 'Icon' ? T('Choose an icon (.ico)…') : T('Choose a picture…');
				pick.addEventListener('click', () => pickFiles(false, r.type === 'Icon').then((paths) => {
					if (paths.length) apply([{ op: 'setImage', id, prop: r.name, value: paths[0] }], state.selection);
				}));
				value.append(input, pick);
				if (r.preview) {
					const clear = el('button', 'mini', '✕');
					clear.title = T('Remove the picture');
					clear.addEventListener('click', () => apply([{ op: 'setImage', id, prop: r.name, value: '' }], state.selection));
					value.append(clear);
				}
				break;
			}
			case 'images': {
				const input = textInput(T('({0} images)', (r.items || []).length), () => undefined);
				input.readOnly = true;
				const edit = el('button', 'mini', '…');
				edit.title = T('Edit the pictures of the list');
				edit.addEventListener('click', () => editImages(id, r, row));
				value.append(input, edit);
				break;
			}
			case 'readonly': {
				const input = textInput(r.value, () => undefined);
				input.readOnly = true;
				value.append(input);
				break;
			}
			default: {
				const input = textInput(r.value, commit);
				if (r.options && r.options.length) {
					// Suggestions (a DisplayMember from the data source's properties); anything else may be typed.
					const listId = 'options-' + r.name;
					const dl = el('datalist');
					dl.id = listId;
					for (const o of r.options) { const opt = el('option'); opt.value = o; dl.append(opt); }
					input.setAttribute('list', listId);
					value.append(dl);
				}
				value.append(input);
			}
		}
		addReset(value, id, r);
		return row;
	}

	function addReset(value, id, r) {
		if (r.modified && r.name !== 'Name' && r.editor !== 'readonly' && r.editor !== 'collection' && r.editor !== 'styles' && r.editor !== 'image' && r.editor !== 'images') {
			const reset = el('button', 'mini', '↺');
			reset.title = T('Reset to the default');
			reset.addEventListener('click', () => apply([{ op: 'resetProp', id, prop: r.name }], state.selection));
			value.append(reset);
		}
	}

	// --- visual property editors -----------------------------------------------------------------

	// --- smart tags (decision 186) ---------------------------------------------------------------------

	/** The arrow at the selected control's top right corner, and its Tasks panel when open. */
	function drawSmartTag(canvas, it) {
		const width = parseFloat(canvas.style.width) || 0;
		const x = it.x + it.w + 18 <= width ? it.x + it.w + 3 : it.x + it.w - 16;
		const y = Math.max(0, it.y - 2);
		const glyph = el('div', 'handle smart-glyph' + (state.smartOpen === it.id ? ' on' : ''), '◂');
		glyph.title = T('{0} Tasks', shortType(it.type));
		glyph.style.left = x + 'px';
		glyph.style.top = y + 'px';
		glyph.addEventListener('mousedown', (e) => {
			e.stopPropagation();
			e.preventDefault();
			state.smartOpen = state.smartOpen === it.id ? null : it.id;
			refreshSelection();
			if (state.smartOpen && state.tab === 'events') post({ type: 'properties', id: it.id });
		});
		canvas.append(glyph);
		if (state.smartOpen === it.id) canvas.append(smartPanel(it, x + 16, y));
	}

	function smartPanel(it, x, y) {
		const panel = el('div', 'handle smart-panel');
		panel.style.left = x + 'px';
		panel.style.top = y + 'px';
		for (const type of ['mousedown', 'click', 'dblclick', 'contextmenu']) panel.addEventListener(type, (e) => e.stopPropagation());
		panel.append(el('div', 'smart-title', T('{0} Tasks', shortType(it.type))));
		const rows = state.props && state.props.id === it.id ? state.props.rows : null;
		for (const action of it.smartTag) {
			const line = el('div', 'smart-line');
			if (action.verb) {
				const link = el('button', 'smart-link', T(action.label));
				link.dataset.verb = action.verb;
				link.addEventListener('click', () => apply([{ op: 'verb', id: it.id, value: action.verb }], [it.id]));
				line.append(link);
			} else if (action.edit) {
				const link = el('button', 'smart-link', T(action.label));
				link.dataset.edit = action.edit;
				link.addEventListener('click', () => openPropertyEditor(it.id, action.edit));
				line.append(link);
			} else {
				const r = rows && rows.find((row) => row.name === action.prop);
				line.append(el('span', 'smart-label', T(action.label)));
				line.append(r ? smartEditor(it.id, r, action) : el('span', 'hint', '…'));
			}
			panel.append(line);
		}
		return panel;
	}

	/** A property in the Tasks panel: a check box for a bool (the other way round for "Enable Editing"), a list, or text. */
	function smartEditor(id, r, action) {
		const commit = (v) => { if (v !== r.value) apply([{ op: 'setProp', id, prop: r.name, value: v }], [id]); };
		if (r.editor === 'bool') {
			const cb = el('input');
			cb.type = 'checkbox';
			cb.dataset.prop = r.name;
			cb.checked = (r.value === 'True') !== !!action.invert;
			cb.addEventListener('change', () => commit(cb.checked !== !!action.invert ? 'True' : 'False'));
			return cb;
		}
		if (r.editor === 'enum' || r.editor === 'component') {
			const s = el('select');
			s.dataset.prop = r.name;
			for (const o of r.options || []) { const opt = el('option', '', optionLabel(o)); opt.value = o; s.append(opt); }
			s.value = r.value ?? '';
			s.addEventListener('change', () => commit(s.value));
			return s;
		}
		const input = textInput(r.value, commit);
		input.dataset.prop = r.name;
		if (r.options && r.options.length) {
			const listId = 'smart-options-' + r.name;
			const dl = el('datalist');
			dl.id = listId;
			for (const o of r.options) { const opt = el('option'); opt.value = o; dl.append(opt); }
			input.setAttribute('list', listId);
			const wrap = el('span');
			wrap.append(dl, input);
			return wrap;
		}
		return input;
	}

	function imageThumb(preview) {
		const image = el('img', 'thumb');
		image.alt = '';
		image.loading = 'lazy';
		image.src = 'data:image/png;base64,' + preview;
		return image;
	}

	function imageChoiceEditor(panel, r, commit) {
		const list = el('div', 'image-choices');
		for (const [i, choice] of (r.options || []).entries()) {
			const title = r.items?.[i] || T('(none)');
			const button = el('button', 'image-option');
			button.title = title;
			const selected = choice.toLowerCase() === String(r.value || '').toLowerCase();
			button.classList.toggle('on', selected);
			button.setAttribute('aria-pressed', String(selected));
			const thumb = el('span', 'image-option-icon');
			if (r.previews?.[i]) thumb.append(imageThumb(r.previews[i]));
			button.append(thumb, el('span', 'image-option-label', title));
			button.addEventListener('click', () => commit(choice));
			button.addEventListener('keydown', (event) => {
				const target = event.key === 'ArrowDown' ? button.nextElementSibling
					: event.key === 'ArrowUp' ? button.previousElementSibling
					: event.key === 'Home' ? list.firstElementChild
					: event.key === 'End' ? list.lastElementChild : null;
				if (event.key.startsWith('Arrow') || event.key === 'Home' || event.key === 'End') {
					event.preventDefault();
					event.stopPropagation();
					target?.focus();
				}
			});
			list.append(button);
		}
		panel.append(list);
	}

	/** Anchor as VS edits it: a box with a bar to each side, each bar on or off. */
	function anchorEditor(panel, r, commit) {
		const set = new Set((r.value || '').split(',').map((s) => s.trim()).filter((s) => s && s !== 'None'));
		const box = el('div', 'anchor-box');
		box.append(el('div', 'anchor-control'));
		for (const side of ['Top', 'Left', 'Right', 'Bottom']) {
			const bar = el('button', 'anchor-bar ' + side.toLowerCase() + (set.has(side) ? ' on' : ''));
			bar.title = side;
			bar.dataset.side = side;
			bar.addEventListener('click', () => {
				if (set.has(side)) set.delete(side); else set.add(side);
				const order = ['Top', 'Bottom', 'Left', 'Right'].filter((s) => set.has(s));
				commit(order.length ? order.join(', ') : 'None');
			});
			box.append(bar);
		}
		panel.append(box);
	}

	/** Dock as VS edits it: Top, Left, Fill, Right, Bottom around the middle, None below. */
	function dockEditor(panel, r, commit) {
		const grid = el('div', 'dock-grid');
		for (const place of ['Top', 'Left', 'Fill', 'Right', 'Bottom', 'None']) {
			const b = el('button', 'dock-cell ' + place.toLowerCase() + (r.value === place ? ' on' : ''), place === 'None' ? T('None') : '');
			b.title = place;
			b.dataset.dock = place;
			b.addEventListener('click', () => commit(place));
			grid.append(b);
		}
		panel.append(grid);
	}

	/** VS's color picker: Custom (a palette), Web and System (the known colors by name). */
	function colorEditor(panel, r, commit) {
		const tabs = el('div', 'picker-tabs');
		const body = el('div', 'picker-body');
		const palette = ['255, 255, 255', '255, 192, 192', '255, 224, 192', '255, 255, 192', '192, 255, 192', '192, 255, 255', '192, 192, 255', '255, 192, 255',
			'224, 224, 224', '255, 128, 128', '255, 192, 128', '255, 255, 128', '128, 255, 128', '128, 255, 255', '128, 128, 255', '255, 128, 255',
			'192, 192, 192', '255, 0, 0', '255, 128, 0', '255, 255, 0', '0, 255, 0', '0, 255, 255', '0, 0, 255', '255, 0, 255',
			'128, 128, 128', '192, 0, 0', '192, 64, 0', '192, 192, 0', '0, 192, 0', '0, 192, 192', '0, 0, 192', '192, 0, 192',
			'64, 64, 64', '128, 0, 0', '128, 64, 0', '128, 128, 0', '0, 128, 0', '0, 128, 128', '0, 0, 128', '128, 0, 128',
			'0, 0, 0', '64, 0, 0', '128, 64, 64', '64, 64, 0', '0, 64, 0', '0, 64, 64', '0, 0, 64', '64, 0, 64'];
		const show = (which) => {
			body.textContent = '';
			tabs.querySelectorAll('button').forEach((b) => b.classList.toggle('on', b.dataset.tab === which));
			if (which === 'custom') {
				const grid = el('div', 'color-grid');
				for (const c of palette) {
					const cell = el('button', 'color-cell');
					cell.style.background = `rgb(${c})`;
					cell.title = c;
					cell.dataset.color = c;
					cell.addEventListener('click', () => commit(c));
					grid.append(cell);
				}
				body.append(grid);
				return;
			}
			const list = el('div', 'color-list');
			for (const name of (which === 'web' ? r.options : r.systemOptions) || []) {
				const item = el('button', 'color-item' + (r.value === name ? ' on' : ''));
				const sw = el('span', 'swatch');
				sw.style.background = cssColor(name);
				item.append(sw, document.createTextNode(name));
				item.dataset.color = name;
				item.addEventListener('click', () => commit(name));
				list.append(item);
			}
			body.append(list);
			const current = list.querySelector('.on');
			if (current) setTimeout(() => current.scrollIntoView({ block: 'nearest' }), 0);
		};
		for (const [tab, label] of [['custom', T('Custom')], ['web', T('Web')], ['system', T('System')]]) {
			const b = el('button', 'picker-tab', label);
			b.dataset.tab = tab;
			b.addEventListener('click', () => show(tab));
			tabs.append(b);
		}
		panel.append(tabs, body);
		show((r.systemOptions || []).includes(r.value) ? 'system' : (r.options || []).includes(r.value) ? 'web' : 'custom');
	}

	/** The font: family, size and style, written back as "Segoe UI, 9pt, style=Bold, Italic". */
	function fontEditor(panel, r, commit) {
		const m = /^(.*?),\s*([\d.]+)\s*(pt|px|world|point|pixel|in|mm|doc)?(?:,\s*style=(.*))?$/i.exec(r.value || '') || [];
		const family = el('select', 'font-family');
		const families = (r.options || []).slice();
		if (m[1] && !families.includes(m[1])) families.unshift(m[1]);
		for (const f of families) { const o = el('option', '', f); o.value = f; family.append(o); }
		family.value = m[1] || families[0] || '';
		const size = el('input', 'font-size');
		size.type = 'number';
		size.min = '1';
		size.step = '0.25';
		size.value = m[2] || '9';
		const styles = new Set((m[4] || '').split(',').map((s) => s.trim()).filter(Boolean));
		const checks = el('div', 'font-styles');
		const write = () => {
			const list = ['Bold', 'Italic', 'Underline', 'Strikeout'].filter((s) => styles.has(s));
			const unit = m[3] && !/^pt$/i.test(m[3]) ? m[3] : 'pt';
			commit(`${family.value}, ${size.value}${unit}` + (list.length ? `, style=${list.join(', ')}` : ''));
		};
		for (const s of ['Bold', 'Italic', 'Underline', 'Strikeout']) {
			const label = el('label');
			const cb = el('input');
			cb.type = 'checkbox';
			cb.checked = styles.has(s);
			cb.dataset.style = s;
			cb.addEventListener('change', () => { if (cb.checked) styles.add(s); else styles.delete(s); write(); });
			label.append(cb, document.createTextNode(' ' + T(s)));
			checks.append(label);
		}
		family.addEventListener('change', write);
		size.addEventListener('change', write);
		const line = el('div', 'font-line');
		line.append(family, size);
		const sample = el('div', 'font-sample', 'AaBbYyZz 123');
		sample.style.fontFamily = `"${family.value}"`;
		sample.style.fontSize = Math.min(28, (parseFloat(size.value) || 9) * 4 / 3) + 'px';
		sample.style.fontWeight = styles.has('Bold') ? 'bold' : '';
		sample.style.fontStyle = styles.has('Italic') ? 'italic' : '';
		sample.style.textDecoration = [styles.has('Underline') ? 'underline' : '', styles.has('Strikeout') ? 'line-through' : ''].join(' ').trim();
		panel.append(line, checks, sample);
	}

	/** How a choice reads in a list: "(none)", a project class as "Customer (ControlLibrary) — project class". */
	function optionLabel(o) {
		if (o === '') return T('(none)');
		const m = /^typeof\((.*)\)$/.exec(o);
		if (!m) return o;
		const dot = m[1].lastIndexOf('.');
		return T('{0} ({1}) — project class', m[1].slice(dot + 1), dot > 0 ? m[1].slice(0, dot) : '');
	}

	function shortcutEditor(value, r, commit) {
		const initial = r.value === '(none)' ? T('(none)') : r.value;
		const input = textInput(initial, (v) => commit(!v.trim() || v === T('(none)') ? '(none)' : v.trim()));
		const record = el('button', 'mini', '⌨');
		record.title = T('Record shortcut');
		record.setAttribute('aria-label', record.title);
		record.addEventListener('click', () => {
			const controller = new AbortController();
			const options = { signal: controller.signal, capture: true };
			const previous = input.value;
			const hint = T('Press a shortcut. Esc cancels, Backspace clears.');
			input.readOnly = true;
			input.value = '';
			input.placeholder = T('Press keys…');
			input.title = hint;
			input.setAttribute('aria-label', hint);
			record.classList.add('on');
			showHelp(r.label || r.name, hint);
			function stop() {
				controller.abort();
				input.readOnly = false;
				input.value = previous;
				input.placeholder = '';
				input.removeAttribute('title');
				input.removeAttribute('aria-label');
				record.classList.remove('on');
				showHelp(r.label || r.name, r.description || '');
			}
			input.addEventListener('blur', stop, options);
			input.addEventListener('keydown', (e) => {
				const keys = interaction.shortcut(e);
				e.stopImmediatePropagation();
				if (keys !== '' || e.key !== 'Tab') e.preventDefault();
				if (keys === null) return;
				stop();
				if (keys) {
					input.value = keys === '(none)' ? T('(none)') : keys;
					input.blur();
					commit(keys);
				}
			}, options);
			input.focus();
		});
		value.append(input, record);
	}

	function textInput(val, commit) {
		const input = el('input');
		input.type = 'text';
		input.value = val ?? '';
		input.defaultValue = val ?? '';
		input.addEventListener('keydown', (e) => {
			if (e.key === 'Enter') { input.blur(); e.preventDefault(); }
			if (e.key === 'Escape') { input.value = val ?? ''; input.blur(); }
		});
		input.addEventListener('change', () => { if (!state.rebuilding) commit(input.value); });
		return input;
	}

	function editCollection(id, r, row, asText) {
		if (r.itemsFormat === 'components') { editComponents(id, r, row); return; }
		if (r.itemsFormat === 'tree' && r.treeNodes && !asText) { editTree(id, r, row); return; }
		const area = el('textarea');
		area.value = (r.items || []).join('\n');
		area.rows = Math.min(12, Math.max(4, (r.items || []).length + 1));
		area.style.width = '100%';
		area.title = r.itemsFormat === 'tree' ? T('One node per line; indent a child two spaces under its parent (Tab / Shift+Tab)')
			: r.itemsFormat === 'columns' ? T('One item per line; separate the sub-items with |')
			: T('Edit items, one per line');
		area.placeholder = area.title;
		if (r.itemsFormat === 'tree') {
			// Tab and Shift+Tab indent and outdent the current line, as the levels of the tree.
			area.addEventListener('keydown', (e) => {
				if (e.key !== 'Tab') return;
				e.preventDefault();
				const start = area.value.lastIndexOf('\n', area.selectionStart - 1) + 1;
				const caret = area.selectionStart;
				if (e.shiftKey) {
					if (area.value.startsWith('  ', start)) {
						area.value = area.value.slice(0, start) + area.value.slice(start + 2);
						area.selectionStart = area.selectionEnd = Math.max(start, caret - 2);
					}
				} else {
					area.value = area.value.slice(0, start) + '  ' + area.value.slice(start);
					area.selectionStart = area.selectionEnd = caret + 2;
				}
			});
		}
		const ok = button('OK', T('Replace the items'), () => {
			const values = area.value.split(/\r?\n/).filter((l, i, a) => !(i === a.length - 1 && l === ''));
			apply([{ op: 'setItems', id, prop: r.name, values }], state.selection);
		});
		const box = el('div');
		box.append(area, ok);
		row.after(box);
		area.focus();
	}

	/**
	 * A collection of components (TabPages, a menu's Items, Columns), as VS's collection editor: one line
	 * per element with its caption, added, removed and reordered in place. Each line carries the element
	 * it stands for, so a renamed tab page keeps the controls on it.
	 */
	function editComponents(id, r, row) {
		const next = row.nextSibling;
		if (next && next.classList && next.classList.contains('coll-editor')) { next.remove(); return; }
		const lines = (r.items || []).map((text, i) => ({ id: (r.itemIds || [])[i] || '', text, separator: (r.itemTypes || [])[i] === 'ToolStripSeparator', type: (r.itemTypes || [])[i] }));
		const strip = r.type === 'ToolStripItemCollection';
		const types = r.newTypes || [];
		const box = el('div', 'coll-editor');
		const list = el('div', 'coll-list');
		// A new strip item says its type ("+ToolStripComboBox"); "-" typed as a caption is a separator, as before.
		const newId = (l) => {
			if (!types.length || !l.type) return '';
			if (strip && l.type === types[0] && l.text.trim() === '-') return types.includes('ToolStripSeparator') ? '+ToolStripSeparator' : '';
			return '+' + l.type;
		};
		const ok = () => {
			apply([{ op: 'setItems', id, prop: r.name, values: lines.map((l) => l.text), ids: lines.map((l) => l.id || newId(l)) }], state.selection);
		};
		const draw = (focus) => {
			list.textContent = '';
			lines.forEach((line, i) => {
				const n = el('div', 'coll-row');
				if (types.length) {
					// The kind of item, as VS's Items Collection Editor shows it; a new one's is picked here.
					const short = (t) => (t || '').replace(/^ToolStrip/, '').replace(/^DataGrid(.+)Column$/, '$1') || t;
					if (line.id) {
						const label = el('span', 'item-type', short(line.type));
						label.title = line.type || '';
						n.append(label);
					} else {
						const pick = el('select', 'item-type');
						for (const t of types) { const o = el('option', '', short(t)); o.value = t; pick.append(o); }
						pick.value = line.type || types[0];
						pick.title = T('The kind of item');
						pick.addEventListener('change', () => { line.type = pick.value; });
						n.append(pick);
					}
				}
				const input = el('input');
				input.type = 'text';
				input.value = line.text;
				input.placeholder = line.id ? '' : T('(new)');
				input.readOnly = line.separator;
				input.title = line.separator ? T('Separator') : line.id ? line.id : T('(new)');
				input.addEventListener('input', () => { line.text = input.value; });
				input.addEventListener('keydown', (e) => {
					if (e.key === 'Enter') { e.preventDefault(); ok(); }
					if (e.key === 'Escape') { e.preventDefault(); box.remove(); }
				});
				const move = (d) => {
					const j = i + d;
					if (j < 0 || j >= lines.length) return;
					[lines[i], lines[j]] = [lines[j], lines[i]];
					draw(j);
				};
				const up = el('button', 'mini', '↑');
				up.title = T('Move up');
				up.disabled = i === 0;
				up.addEventListener('click', () => move(-1));
				const down = el('button', 'mini', '↓');
				down.title = T('Move down');
				down.disabled = i === lines.length - 1;
				down.addEventListener('click', () => move(1));
				const del = el('button', 'mini', '✕');
				del.title = T('Remove (with everything in it)');
				del.addEventListener('click', () => { lines.splice(i, 1); draw(Math.min(i, lines.length - 1)); });
				n.append(input, up, down, del);
				list.append(n);
				if (i === focus) input.focus();
			});
		};
		const add = button(T('Add'), strip ? T('Add an element; type - for a separator') : T('Add an element'), () => {
			lines.push({ id: '', text: '', type: types[0] });
			draw(lines.length - 1);
		});
		const bar = el('div', 'coll-bar');
		bar.append(add, button('OK', T('Apply the changes'), ok), button(T('Cancel'), T('Close without changes'), () => box.remove()));
		box.append(list, bar);
		row.after(box);
		draw(0);
	}

	/**
	 * A table's columns or rows, as VS's Column and Row Styles dialog: each track's size type (Absolute pixels,
	 * Percent of what is left, AutoSize to its controls) and size, added, removed and reordered - the controls
	 * go along with their tracks; those of a removed one move to free cells.
	 */
	function editStyles(id, r, row) {
		const next = row.nextSibling;
		if (next && next.classList && next.classList.contains('coll-editor')) { next.remove(); return; }
		const columns = r.name === 'Columns';
		const table = itemById(id) && itemById(id).table;
		const pixels = table ? (columns ? table.columns : table.rows) : [];
		const lines = (r.items || []).map((text, i) => ({ id: '#' + i, ...G.parseStyle(text), px: pixels[i] }));
		const box = el('div', 'coll-editor styles-editor');
		const list = el('div', 'coll-list');
		const total = el('div', 'styles-total');
		const ok = () => apply([{ op: 'setStyles', id, prop: columns ? 'ColumnStyles' : 'RowStyles', values: lines.map(G.formatStyle), ids: lines.map((l) => l.id) }], state.selection);
		const sum = () => {
			const p = lines.filter((l) => l.type === 'Percent').reduce((s, l) => s + l.size, 0);
			total.textContent = lines.some((l) => l.type === 'Percent') ? T('Percent total: {0}% (shares are relative)', Math.round(p * 100) / 100) : '';
		};
		const draw = (focus) => {
			list.textContent = '';
			lines.forEach((line, i) => {
				const n = el('div', 'coll-row style-row');
				n.append(el('span', 'style-index', String(i + 1)));
				const type = el('select');
				for (const t of ['Absolute', 'Percent', 'AutoSize']) { const o = el('option', '', T(t)); o.value = t; type.append(o); }
				type.value = line.type;
				const size = el('input');
				size.type = 'number';
				size.min = '0';
				size.step = 'any';
				size.value = line.type === 'AutoSize' ? '' : String(line.size);
				size.disabled = line.type === 'AutoSize';
				size.title = line.type === 'Percent' ? T('Percent') : T('Pixels');
				type.addEventListener('change', () => {
					// A sensible size for the new type: the pixels it has now, or an even share.
					if (type.value === 'Absolute' && line.type !== 'Absolute') line.size = line.px || 100;
					if (type.value === 'Percent' && line.type !== 'Percent') line.size = Math.round(100 / lines.length * 100) / 100;
					line.type = type.value;
					draw(i);
				});
				size.addEventListener('input', () => { line.size = Math.max(0, Number(size.value) || 0); sum(); });
				size.addEventListener('keydown', (e) => {
					if (e.key === 'Enter') { e.preventDefault(); ok(); }
					if (e.key === 'Escape') { e.preventDefault(); box.remove(); }
				});
				const px = el('span', 'style-px', line.px !== undefined ? line.px + ' px' : T('(new)'));
				const move = (d) => {
					const j = i + d;
					if (j < 0 || j >= lines.length) return;
					[lines[i], lines[j]] = [lines[j], lines[i]];
					draw(j);
				};
				const up = el('button', 'mini', '↑');
				up.title = T('Move up');
				up.disabled = i === 0;
				up.addEventListener('click', () => move(-1));
				const down = el('button', 'mini', '↓');
				down.title = T('Move down');
				down.disabled = i === lines.length - 1;
				down.addEventListener('click', () => move(1));
				const ins = el('button', 'mini', '+');
				ins.title = T('Insert one before this');
				ins.addEventListener('click', () => { lines.splice(i, 0, { id: '', type: line.type, size: line.size }); draw(i); });
				const del = el('button', 'mini', '✕');
				del.title = T('Remove (its controls move to free cells)');
				del.disabled = lines.length === 1;
				del.addEventListener('click', () => { lines.splice(i, 1); draw(Math.min(i, lines.length - 1)); });
				n.append(type, size, px, up, down, ins, del);
				list.append(n);
				if (i === focus) (size.disabled ? type : size).focus();
			});
			sum();
		};
		const add = button(T('Add'), columns ? T('Add a column at the end') : T('Add a row at the end'), () => {
			const last = lines[lines.length - 1];
			lines.push({ id: '', type: last ? last.type : 'Percent', size: last ? last.size : 50 });
			draw(lines.length - 1);
		});
		const bar = el('div', 'coll-bar');
		bar.append(add, button('OK', T('Apply the changes'), ok), button(T('Cancel'), T('Close without changes'), () => box.remove()));
		box.append(list, total, bar);
		row.after(box);
		draw(0);
	}

	// --- files: pictures for the grid, through the extension's open dialog ---------------------------

	const pickRequests = new Map();
	let pickNext = 1;

	/** Asks the extension for files (a picture, or several; an icon); resolves to their paths, [] when cancelled. */
	function pickFiles(many, icon, cursor = false) {
		const requestId = pickNext++;
		return new Promise((resolve) => {
			pickRequests.set(requestId, resolve);
			post({ type: 'pickFiles', requestId, many, icon: !!icon, cursor });
		});
	}

	window.addEventListener('message', (e) => {
		const m = e.data;
		if (m.type !== 'pickedFiles' || !pickRequests.has(m.requestId)) return;
		const resolve = pickRequests.get(m.requestId);
		pickRequests.delete(m.requestId);
		resolve(m.paths || []);
	});

	/**
	 * An ImageList's pictures, as VS's Images Collection Editor: each with its thumbnail and name, reordered and
	 * removed; "Add…" picks files. OK writes them (the list's ImageStream goes to the form's .resx).
	 */
	/**
	 * The TreeNode Editor, as VS has it: the nodes as a tree (Add Root, Add Child, Delete, moved up, down, in and out),
	 * the selected node's Text, Name, pictures (the tree's ImageList), Tag, ToolTipText and Checked beside it.
	 * OK sends the whole tree (setTreeNodes); "As text…" edits the texts as indented lines instead.
	 */
	function editTree(id, r, row) {
		const next = row.nextSibling;
		if (next && next.classList && next.classList.contains('coll-editor')) { next.remove(); return; }
		const nodes = (r.treeNodes || []).map((n) => ({ ...n }));
		let current = nodes.length ? 0 : -1;
		const box = el('div', 'coll-editor tree-editor');
		const list = el('div', 'tree-list');
		const props = el('div', 'tree-props');
		const end = (i) => { let j = i + 1; while (j < nodes.length && nodes[j].depth > nodes[i].depth) j++; return j; };
		const prevSibling = (i) => { for (let k = i - 1; k >= 0; k--) { if (nodes[k].depth === nodes[i].depth) return k; if (nodes[k].depth < nodes[i].depth) return -1; } return -1; };
		const parentOf = (i) => { for (let k = i - 1; k >= 0; k--) if (nodes[k].depth < nodes[i].depth) return k; return -1; };
		const freshName = () => { let n = 0; while (nodes.some((x) => x.name === 'Node' + n)) n++; return 'Node' + n; };
		const block = (i) => nodes.slice(i, end(i));
		const move = (from, to) => { const b = nodes.splice(from, end(from) - from); nodes.splice(to, 0, ...b); return to; };
		const ops = {
			root: () => { const name = freshName(); nodes.push({ from: null, depth: 0, text: name, name, image: '', selectedImage: '', stateImage: '', tag: '', toolTipText: '', checked: false }); current = nodes.length - 1; },
			child: () => {
				if (current < 0) return ops.root();
				const name = freshName();
				const at = end(current);
				nodes.splice(at, 0, { from: null, depth: nodes[current].depth + 1, text: name, name, image: '', selectedImage: '', stateImage: '', tag: '', toolTipText: '', checked: false });
				current = at;
			},
			del: () => { if (current < 0) return; nodes.splice(current, end(current) - current); current = Math.min(current, nodes.length - 1); },
			up: () => { const p = prevSibling(current); if (p >= 0) current = move(current, p); },
			down: () => {
				const after = end(current);
				if (after >= nodes.length || nodes[after].depth !== nodes[current].depth) return;
				const size = end(current) - current;
				const target = end(after) - size;
				current = move(current, target);
			},
			in: () => { const p = prevSibling(current); if (p < 0) return; for (const n of block(current)) n.depth++; },
			out: () => {
				const parent = parentOf(current);
				if (parent < 0) return;
				const size = end(current) - current;
				for (const n of block(current)) n.depth--;
				// After the rest of its old parent's children: it becomes the parent's next sibling.
				let after = current + size;
				while (after < nodes.length && nodes[after].depth > nodes[parent].depth) after++;
				current = move(current, after - size);
			},
		};
		const field = (label, input) => {
			const l = el('label', 'tree-field');
			const s = el('span', '', label);
			s.title = label;
			(input.querySelector('select') || input).setAttribute('aria-label', label);
			l.append(s, input);
			return l;
		};
		const imageSelect = (key) => {
			const stateImage = key === 'stateImage';
			const images = (stateImage ? r.treeStateImages : r.treeImages) || [];
			const previews = (stateImage ? r.statePreviews : r.previews) || [];
			const s = el('select');
			const add = (value, text) => { const o = el('option', '', text); o.value = value; s.append(o); };
			add('', stateImage ? T('(none)') : T('(default)'));
			if (!stateImage) add('#-2', T('(none)'));
			for (const img of images) add(img, img.startsWith('##') ? img.slice(1) : img);
			const n = nodes[current];
			if (n[key] && n[key] !== '#-2' && !images.includes(n[key])) add(n[key], n[key]);
			s.value = n[key] || '';
			s.dataset.field = key;
			const field = el('span', 'tree-image-select');
			const thumb = el('span', 'tree-image-icon');
			const refresh = () => {
				const index = /^#\d+$/.test(s.value) ? Number(s.value.slice(1)) : images.indexOf(s.value);
				thumb.replaceChildren();
				if (previews[index]) thumb.append(imageThumb(previews[index]));
			};
			s.addEventListener('change', () => { n[key] = s.value; refresh(); drawList(); });
			refresh();
			field.append(thumb, s);
			return field;
		};
		const text = (key) => {
			const input = el('input');
			input.type = 'text';
			input.value = nodes[current][key] || '';
			input.dataset.field = key;
			input.addEventListener('input', () => { nodes[current][key] = input.value; if (key === 'text') drawList(); });
			return input;
		};
		const drawProps = () => {
			props.textContent = '';
			if (current < 0) { props.append(el('div', 'hint', T('No nodes: Add Root adds one.'))); return; }
			const check = el('input');
			check.type = 'checkbox';
			check.checked = !!nodes[current].checked;
			check.dataset.field = 'checked';
			check.addEventListener('change', () => { nodes[current].checked = check.checked; });
			props.append(field('Text', text('text')), field('Name', text('name')), field('ImageKey', imageSelect('image')),
				field('SelectedImageKey', imageSelect('selectedImage')), field('StateImageKey', imageSelect('stateImage')),
				field('Tag', text('tag')), field('ToolTipText', text('toolTipText')), field('Checked', check));
		};
		const drawList = () => {
			list.textContent = '';
			nodes.forEach((n, i) => {
				const item = el('div', 'tree-node' + (i === current ? ' on' : ''));
				item.style.paddingLeft = (4 + n.depth * 16) + 'px';
				const index = /^#\d+$/.test(n.image) ? Number(n.image.slice(1)) : (r.treeImages || []).indexOf(n.image);
				const preview = (r.previews || [])[index];
				if (preview) { const t = el('img', 'thumb'); t.src = 'data:image/png;base64,' + preview; t.alt = ''; item.append(t); }
				item.append(document.createTextNode(n.text || '(' + n.name + ')'));
				item.dataset.index = String(i);
				item.addEventListener('click', () => { current = i; drawList(); drawProps(); });
				list.append(item);
			});
		};
		const act = (name) => () => { ops[name](); drawList(); drawProps(); };
		const tools = el('div', 'coll-bar tree-tools');
		tools.append(button(T('Add Root'), T('Add a node at the top level'), act('root')), button(T('Add Child'), T('Add a node under the selected one'), act('child')),
			button('✕', T('Remove the node and its children'), act('del')), button('↑', T('Move up'), act('up')), button('↓', T('Move down'), act('down')),
			button('←', T('Out: a sibling of its parent'), act('out')), button('→', T('In: a child of the node above'), act('in')));
		const ok = () => apply([{ op: 'setTreeNodes', id, value: JSON.stringify(nodes) }], state.selection);
		const bar = el('div', 'coll-bar');
		bar.append(button('OK', T('Apply the changes'), ok), button(T('Cancel'), T('Close without changes'), () => box.remove()),
			button(T('As text…'), T('Edit the texts as indented lines'), () => { box.remove(); editCollection(id, r, row, true); }));
		const body = el('div', 'tree-body');
		body.append(list, props);
		box.append(tools, body, bar);
		row.after(box);
		drawList();
		drawProps();
	}

	function editImages(id, r, row) {
		const next = row.nextSibling;
		if (next && next.classList && next.classList.contains('coll-editor')) { next.remove(); return; }
		const lines = (r.items || []).map((key, i) => ({ id: (r.itemIds || [])[i], key, preview: (r.previews || [])[i] }));
		const box = el('div', 'coll-editor images-editor');
		const list = el('div', 'coll-list');
		const ok = () => apply([{ op: 'setImages', id, prop: r.name, values: lines.map((l) => l.key), ids: lines.map((l) => l.id) }], state.selection);
		const draw = () => {
			list.textContent = '';
			lines.forEach((line, i) => {
				const n = el('div', 'coll-row image-row');
				if (line.preview) { const t = el('img', 'thumb'); t.src = 'data:image/png;base64,' + line.preview; t.alt = ''; n.append(t); }
				else n.append(el('span', 'thumb new', '+'));
				const key = el('input');
				key.type = 'text';
				key.value = line.key;
				key.title = line.preview ? T('The name of the picture (Images.SetKeyName)') : line.id;
				key.addEventListener('input', () => { line.key = key.value; });
				const move = (d) => { const j = i + d; if (j < 0 || j >= lines.length) return; [lines[i], lines[j]] = [lines[j], lines[i]]; draw(); };
				const up = el('button', 'mini', '↑'); up.title = T('Move up'); up.disabled = i === 0; up.addEventListener('click', () => move(-1));
				const down = el('button', 'mini', '↓'); down.title = T('Move down'); down.disabled = i === lines.length - 1; down.addEventListener('click', () => move(1));
				const del = el('button', 'mini', '✕'); del.title = T('Remove'); del.addEventListener('click', () => { lines.splice(i, 1); draw(); });
				n.append(key, up, down, del);
				list.append(n);
			});
		};
		const add = button(T('Add…'), T('Add pictures from files'), () => pickFiles(true, false).then((paths) => {
			for (const p of paths) lines.push({ id: p, key: p.split(/[\\/]/).pop(), preview: null });
			draw();
		}));
		const bar = el('div', 'coll-bar');
		bar.append(add, button('OK', T('Apply the changes'), ok), button(T('Cancel'), T('Close without changes'), () => box.remove()));
		box.append(list, bar);
		row.after(box);
		draw();
	}

	/** The CSS color of a grid value: "R, G, B", "A, R, G, B", a web name, or a system color (its swatch from the host). */
	function cssColor(text) {
		if (!text) return 'transparent';
		if (state.swatches && state.swatches[text]) return state.swatches[text];
		const parts = text.split(',').map((s) => s.trim());
		if (parts.length === 3 && parts.every((p) => /^\d+$/.test(p))) return `rgb(${parts.join(',')})`;
		if (parts.length === 4 && parts.every((p) => /^\d+$/.test(p))) return `rgba(${parts[1]},${parts[2]},${parts[3]},${parts[0] / 255})`;
		return text.replace(/\s+/g, '').toLowerCase();
	}

	function eventRow(id, r) {
		const row = el('div', 'row');
		const name = el('div', 'name' + (r.handler ? ' modified' : ''), r.name);
		name.title = `${r.description}\n(${r.parameters})`;
		row.addEventListener('mouseenter', () => showHelp(r.name, `${r.description} ${T('Handler')}: void (${r.parameters})`));
		const value = el('div', 'value');
		const input = textInput(r.handler || '', (v) => apply([{ op: 'setEvent', id, event: r.name, handler: v.trim() }], state.selection));
		input.placeholder = '';
		// VS: double-click creates the handler with the default name (or goes to the existing one).
		const createOrGo = () => {
			if (r.handler) post({ type: 'gotoHandler', handler: r.handler });
			else apply([{ op: 'setEvent', id, event: r.name, handler: r.defaultHandler }], state.selection);
		};
		input.addEventListener('dblclick', createOrGo);
		value.append(input);
		if (r.handler) {
			const go = el('button', 'mini go', '→');
			go.title = T('Go to the handler');
			go.addEventListener('click', createOrGo);
			const unbind = el('button', 'mini unbind', '✕');
			unbind.title = T('Remove the binding (the method stays in the code)');
			unbind.addEventListener('click', () => apply([{ op: 'setEvent', id, event: r.name, handler: '' }], state.selection));
			value.append(go, unbind);
		} else {
			// One click instead of typing a name and pressing Enter: the stub is written and opened.
			const create = el('button', 'mini create', '+');
			create.title = T('Create the handler {0}', r.defaultHandler);
			create.addEventListener('click', createOrGo);
			value.append(create);
		}
		name.addEventListener('dblclick', createOrGo);
		row.append(name, value);
		return row;
	}

	// Default-event double-clicks arrive as an events answer; finish the gesture here.
	window.addEventListener('message', (e) => {
		const m = e.data;
		if (m.type !== 'events' || state.pendingDefaultEvent === undefined || m.id !== state.pendingDefaultEvent) return;
		const id = state.pendingDefaultEvent;
		state.pendingDefaultEvent = undefined;
		const def = m.rows.find((r) => r.isDefault);
		if (!def) return;
		if (def.handler) post({ type: 'gotoHandler', handler: def.handler });
		else apply([{ op: 'setEvent', id, event: def.name, handler: def.defaultHandler }], state.selection);
	});

	// --- Format: alignment of a multiple selection --------------------------------------------------

	function alignBar() {
		const bar = el('div', 'align-bar');
		const cmds = [
			['⇤', 'left', T('Align lefts')], ['↔', 'center', T('Align centers')], ['⇥', 'right', T('Align rights')],
			['⤒', 'top', T('Align tops')], ['↕', 'middle', T('Align middles')], ['⤓', 'bottom', T('Align bottoms')],
			['W', 'sameWidth', T('Make same width')], ['H', 'sameHeight', T('Make same height')], ['▣', 'sameSize', T('Make same size')],
			['|‥|', 'spaceX', T('Make horizontal spacing equal')], ['≡', 'spaceY', T('Make vertical spacing equal')],
		];
		for (const [label, how, title] of cmds) bar.append(button(label, title + ' ' + T('(to the last selected)'), () => alignSelection(how)));
		return bar;
	}

	function alignSelection(how) {
		const ids = movableSelection();
		if (ids.length < 2) return;
		const rects = {};
		for (const id of ids) { const it = itemById(id); rects[id] = { x: it.x, y: it.y, w: it.w, h: it.h }; }
		const primary = ids.includes(primaryId()) ? primaryId() : ids[ids.length - 1];
		const out = how === 'spaceX' ? G.spaceEvenly(rects, 'x') : how === 'spaceY' ? G.spaceEvenly(rects, 'y') : G.align(rects, primary, how);
		const ops = [];
		for (const id of ids) {
			const it = itemById(id), r = out[id];
			if (r.x === it.x && r.y === it.y && r.w === it.w && r.h === it.h) continue;
			ops.push({ op: 'setBounds', id, x: it.left + (r.x - it.x), y: it.top + (r.y - it.y), w: r.w, h: r.h });
		}
		apply(ops, state.selection);
	}

	// --- status and toasts --------------------------------------------------------------------------

	function renderStatus(text) {
		const s = $('status');
		if (text) { s.textContent = text; return; }
		const v = state.view;
		if (!v) { s.textContent = ''; return; }
		const it = itemById(primaryId());
		s.textContent = it
			? `${it.id} (${shortType(it.type)})  ·  ${it.cell ? T('column {0}, row {1}', it.cell[0], it.cell[1]) : it.flowIndex !== undefined && it.flowIndex !== null ? T('position {0} in {1}', it.flowIndex + 1, it.parent) : it.left + ', ' + it.top}  ·  ${it.w} × ${it.h}${it.dock !== 'None' ? '  ·  Dock ' + it.dock : ''}`
			: `${v.className}  ·  ${v.width} × ${v.height}` + (state.selection.length > 1 ? '  ·  ' + T('{0} selected', state.selection.length) : '');
	}

	let toastTimer;
	function toast(message, kind) {
		document.querySelectorAll('.toast').forEach((n) => n.remove());
		const t = el('div', 'toast ' + (kind || ''), message);
		document.body.append(t);
		clearTimeout(toastTimer);
		toastTimer = setTimeout(() => t.remove(), kind === 'error' ? 8000 : 3000);
		t.addEventListener('click', () => t.remove());
	}

	renderAll();
	post({ type: 'ready' });
})();
