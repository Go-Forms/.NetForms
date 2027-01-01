const assert = require('node:assert/strict');
const test = require('node:test');
const { shortcut, prepareEditor, takeEditor, bindToolboxButton, paneWidths } = require('../media/interaction.js');

test('resizing keeps room for the form, respects hidden panes and restores preferred widths', () => {
	const widths = { toolbox: 190, inspector: 300 };
	assert.deepEqual(paneWidths(1280, widths), widths);
	assert.deepEqual(paneWidths(890, { toolbox: 190, inspector: 790 }, 'inspector'), { toolbox: 190, inspector: 500 });
	assert.deepEqual(paneWidths(890, { toolbox: 600, inspector: 300 }, 'toolbox'), { toolbox: 390, inspector: 300 });
	assert.deepEqual(paneWidths(700, { toolbox: 0, inspector: 650 }), { toolbox: 0, inspector: 500 });
	assert.deepEqual(paneWidths(700, { toolbox: 190, inspector: 0 }), { toolbox: 190, inspector: 0 });
	for (const width of [0, 256, 320, 480, 600, 800]) {
		const { toolbox, inspector } = paneWidths(width, widths);
		assert.ok(toolbox >= 0 && inspector >= 0);
		assert.ok(width - toolbox - inspector >= Math.min(200, Math.ceil(width * 0.32)));
	}
	assert.deepEqual(paneWidths(1280, widths), { toolbox: 190, inspector: 300 });
});

test('recorded shortcuts use WinForms syntax for non-Latin layouts and punctuation', () => {
	assert.equal(shortcut({ code: 'KeyT', key: 'е', ctrlKey: true }), 'Ctrl+T');
	assert.equal(shortcut({ code: 'Digit8', key: '*', ctrlKey: true, shiftKey: true, altKey: true }), 'Ctrl+Alt+Shift+8');
	assert.equal(shortcut({ code: 'ArrowDown', altKey: true }), 'Alt+Down');
	assert.equal(shortcut({ code: 'NumpadAdd', metaKey: true }), 'Ctrl+Add');
	assert.equal(shortcut({ code: 'Numpad2', ctrlKey: true }), 'Ctrl+NumPad2');
	assert.equal(shortcut({ code: 'Equal', ctrlKey: true }), 'Ctrl+Oemplus');
	assert.equal(shortcut({ code: 'F24' }), 'F24');
	assert.equal(shortcut({ code: 'Insert', shiftKey: true }), 'Shift+Insert');
	assert.equal(shortcut({ code: 'Delete' }), 'Del');
});

test('recording waits for a valid key and supports cancel, focus navigation and clear', () => {
	assert.equal(shortcut({ code: 'Escape' }), '');
	assert.equal(shortcut({ code: 'Tab' }), '');
	assert.equal(shortcut({ code: 'Backspace' }), '(none)');
	assert.equal(shortcut({ code: 'Backspace', ctrlKey: true }), 'Ctrl+Back');
	assert.equal(shortcut({ code: 'ControlLeft', ctrlKey: true }), null);
	assert.equal(shortcut({ code: 'KeyT', shiftKey: true }), null);
	assert.equal(shortcut({ code: 'KeyT', ctrlKey: true, isComposing: true }), null);
	assert.equal(shortcut({ code: 'Delete', repeat: true }), null);
});

test('a command from Events waits for properties of the actual selection and opens once', () => {
	const state = { tab: 'events', inspectorFilter: 'mouse', smartOpen: 'combo1', props: { id: 'list1' } };
	prepareEditor(state, 'combo1', 'Items');
	assert.equal(state.tab, 'properties');
	assert.equal(state.inspectorFilter, '');
	assert.equal(state.smartOpen, null);
	assert.equal(takeEditor(state, 'list1'), null);
	assert.equal(takeEditor(state, 'combo1'), null);
	state.props = null;
	assert.equal(takeEditor(state, 'combo1'), null);
	state.props = { id: 'combo1' };
	assert.equal(takeEditor(state, 'combo1'), 'Items');
	assert.equal(takeEditor(state, 'combo1'), null);
});

function toolbox() {
	const log = [];
	const view = new EventTarget();
	const button = Object.assign(new EventTarget(), {
		ownerDocument: { defaultView: view },
		setPointerCapture(id) { this.capture = id; },
		hasPointerCapture(id) { return this.capture === id; },
		releasePointerCapture(id) { assert.equal(this.capture, id); this.capture = null; },
	});
	bindToolboxButton(button, () => log.push('click'), () => ({
		move: e => log.push('move ' + e.clientX),
		finish: e => { if (e) log.push('drop ' + e.clientX); },
	}));
	return { log, button, send(type, x = 0, pointerId = 1) {
		const windowEvent = type === 'keydown' || type === 'blur';
		const event = Object.assign(new Event(type), windowEvent
			? { key: 'Escape' }
			: { pointerId, button: 0, isPrimary: true, clientX: x, clientY: 0, detail: x });
		(windowEvent ? view : button).dispatchEvent(event);
	} };
}

test('an actual drag drops exactly once, suppresses the follow-up click and ignores other pointers', () => {
	const { log, button, send } = toolbox();
	send('pointerdown', 5);
	send('pointermove', 8);
	send('pointermove', 50, 2);
	send('pointermove', 80);
	send('pointerup', 90, 2);
	send('pointerup', 100);
	send('click', 1);
	assert.equal(button.capture, null);
	assert.deepEqual(log, ['move 80', 'drop 100']);
	send('pointerdown', 5);
	send('pointerup', 6);
	send('click', 1);
	assert.equal(log.at(-1), 'click');
});

test('Escape, blur, loss of capture and cancellation never place a control', () => {
	for (const type of ['keydown', 'blur', 'lostpointercapture', 'pointercancel']) {
		const { log, button, send } = toolbox();
		send('pointerdown');
		send('pointermove', 45);
		send(type);
		send('pointerup', 90);
		send('click', 1);
		assert.equal(button.capture, null);
		assert.deepEqual(log, ['move 45']);
		send('click', 0);
		assert.deepEqual(log, ['move 45', 'click']);
	}
});
