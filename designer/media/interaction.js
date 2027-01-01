// Input rules shared by the VS Code webview and the Node tests.
(function (root, factory) {
	if (typeof module === 'object' && module.exports) module.exports = factory();
	else root.NetFormsInteraction = factory();
})(typeof self !== 'undefined' ? self : this, function () {
	'use strict';

	const codes = {
		ArrowLeft: 'Left', ArrowRight: 'Right', ArrowUp: 'Up', ArrowDown: 'Down', Space: 'Space', Tab: 'Tab',
		Backspace: 'Back', Delete: 'Del', Insert: 'Insert', Enter: 'Enter', NumpadEnter: 'Enter',
		PageUp: 'PgUp', PageDown: 'PgDn', Home: 'Home', End: 'End', Pause: 'Pause', PrintScreen: 'PrintScreen',
		NumpadAdd: 'Add', NumpadSubtract: 'Subtract', NumpadMultiply: 'Multiply', NumpadDivide: 'Divide',
		NumpadDecimal: 'Decimal', Semicolon: 'OemSemicolon', Equal: 'Oemplus', Comma: 'Oemcomma',
		Minus: 'OemMinus', Period: 'OemPeriod', Slash: 'OemQuestion', Backquote: 'Oemtilde',
		BracketLeft: 'OemOpenBrackets', Backslash: 'OemPipe', BracketRight: 'OemCloseBrackets',
		Quote: 'OemQuotes', IntlBackslash: 'OemBackslash',
	};

	// Write the invariant KeysConverter syntax. A physical key still works with a Cyrillic layout.
	// An empty result ends recording without committing, null waits for another key.
	function shortcut(e) {
		if (e.isComposing || e.repeat) return null;
		const ctrl = e.ctrlKey || e.metaKey;
		const code = e.code || e.key;
		if (code === 'Escape' || (code === 'Tab' && !ctrl && !e.altKey)) return '';
		if (!ctrl && !e.altKey && !e.shiftKey && code === 'Backspace') return '(none)';
		const fn = /^F([1-9]|1\d|2[0-4])$/.test(code);
		if (!ctrl && !e.altKey && !fn && code !== 'Insert' && code !== 'Delete') return null;
		let key = fn ? code : codes[code];
		if (/^Key[A-Z]$/.test(code) || /^Digit[0-9]$/.test(code)) key = code.slice(-1);
		if (/^Numpad[0-9]$/.test(code)) key = 'NumPad' + code.slice(-1);
		if (!key) return null;
		return (ctrl ? 'Ctrl+' : '') + (e.altKey ? 'Alt+' : '') + (e.shiftKey ? 'Shift+' : '') + key;
	}

	function prepareEditor(state, id, name) {
		state.smartOpen = null;
		state.tab = 'properties';
		state.inspectorFilter = '';
		state.pendingEditor = { id, name };
	}

	function takeEditor(state, id) {
		const pending = state.pendingEditor;
		if (!pending || pending.id !== id || state.props?.id !== id || state.tab !== 'properties') return null;
		state.pendingEditor = null;
		return pending.name;
	}

	// Capturing the pointer can also deliver a click on the original button after a drop.
	// A keyboard click must always work, even after a cancelled drag.
	function bindDrag(row, start, click) {
		let dragged = false;
		if (click) row.addEventListener('click', (e) => {
			if (!dragged || e.detail === 0) click();
			dragged = false;
		});
		if (!start) return;
		row.addEventListener('pointerdown', (down) => {
			if (!down.isPrimary || down.button !== 0) return;
			dragged = false;
			const drag = start(down);
			if (!drag) return;
			const controller = new AbortController();
			const options = { signal: controller.signal };
			function finish(e) {
				if (e.pointerId !== undefined && e.pointerId !== down.pointerId) return;
				controller.abort();
				if (row.hasPointerCapture(down.pointerId)) row.releasePointerCapture(down.pointerId);
				drag.finish(dragged && e.type === 'pointerup' ? e : null);
			}
			row.setPointerCapture(down.pointerId);
			row.addEventListener('pointermove', (e) => {
				if (e.pointerId !== down.pointerId) return;
				if (!dragged && Math.hypot(e.clientX - down.clientX, e.clientY - down.clientY) < 4) return;
				dragged = true;
				drag.move(e);
			}, options);
			row.addEventListener('pointerup', finish, options);
			row.addEventListener('pointercancel', finish, options);
			row.addEventListener('lostpointercapture', finish, options);
			const view = row.ownerDocument.defaultView;
			view.addEventListener('blur', finish, options);
			view.addEventListener('keydown', (e) => {
				if (e.key !== 'Escape') return;
				e.preventDefault();
				e.stopPropagation();
				dragged = true;
				finish(e);
			}, { ...options, capture: true });
		});
	}
	function bindToolboxButton(row, click, start) {
		bindDrag(row, start, click);
	}

	// Fit the panes without overwriting the user's preferred sizes when the VS Code
	// group temporarily narrows. Keep a usable area in the middle for the form.
	function paneWidths(total, desired, active) {
		const space = Math.max(0, total - Math.min(200, Math.ceil(total * 0.32)));
		const minLeft = desired.toolbox ? 132 : 0;
		const minRight = desired.inspector ? 240 : 0;
		let toolbox = minLeft ? Math.max(minLeft, Math.min(420, desired.toolbox)) : 0;
		let inspector = minRight ? Math.max(minRight, Math.min(720, desired.inspector)) : 0;
		if (space < minLeft + minRight) {
			toolbox = Math.round(space * minLeft / (minLeft + minRight));
			inspector = space - toolbox;
		} else if (active === 'inspector') {
			toolbox = Math.min(toolbox, space - minRight);
			inspector = Math.min(inspector, space - toolbox);
		} else {
			inspector = Math.min(inspector, space - minLeft);
			toolbox = Math.min(toolbox, space - inspector);
		}
		return { toolbox, inspector };
	}

	return { shortcut, prepareEditor, takeEditor, bindToolboxButton, bindDrag, paneWidths };
});
