// Exercise the exact function serialized into downloaded presentations.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const source = fs.readFileSync(path.join(__dirname, '../src/PublisherStudio.Web/wwwroot/js/publisherInterop.js'), 'utf8');
const start = source.indexOf('function bindPresentationInput()');
const end = source.indexOf('    fitPages();', start);
assert.ok(start > source.indexOf('function websitePresentationRuntime()') && end > start);
const script = new vm.Script(source.slice(start, end));
function setup(showControls = true) {
    const listeners = {};
    const addEventListener = (name, fn) => { listeners[name] = fn; };
    const pad = { connected: true, mapping: 'standard', buttons: [] };
    const surface = { closest: () => null };
    const control = { closest: () => null };
    const editor = { closest: () => true };
    const controls = { contains: target => target === control, dataset: {} };
    const document = { hasFocus: () => true, activeElement: surface, addEventListener };
    const steps = [];
    const state = { animate: false };
    let tick;
    script.runInNewContext({
        showControls, controls, document, addEventListener, window: {},
        navigator: { getGamepads: () => [null, pad] },
        requestAnimationFrame(fn) { assert.ok(!tick); tick = fn; return 1; },
        cancelAnimationFrame() { tick = null; },
        publisherStudioDiagnostics: { report(name, error) { throw error; } },
        nativePresentationControlOwnsClick: event => event.target !== surface,
        runNextClickGroup() { if (!state.animate) return false; steps.push('animate'); return true; },
        goPrevious: () => { steps.push('previous'); },
        goNext: () => { steps.push('next'); },
        replayCurrent: () => { steps.push('replay'); }
    });
    const key = (key, target = surface, options = {}) => {
        let prevented = false;
        listeners.keydown({ key, target, preventDefault() { prevented = true; }, ...options });
        return prevented;
    };
    const frame = async (...held) => {
        const fn = tick;
        assert.ok(fn);
        tick = null;
        pad.buttons = Array.from({ length: 17 }, (_, i) => ({ pressed: held.includes(i) }));
        fn();
        await Promise.resolve();
    };
    return { listeners, document, editor, surface, controls, control, key, frame, steps, state, pad, polling: () => Boolean(tick) };
}
async function check() {
    const test = setup();
    const { frame, steps, listeners, key, controls, state, pad } = test;
    assert.equal(setup(false).polling(), false);
    for (const k of ['Enter', ' ']) assert.equal(key(k, test.control), false);
    for (const k of ['ArrowRight', 'PageUp', 'r', 'Home', 'Enter']) assert.equal(key(k, test.editor), false);
    assert.equal(key('ArrowRight', test.surface, { altKey: true }), false);
    assert.equal(key('ArrowRight', test.surface, { isComposing: true }), false);
    assert.deepEqual(steps, []);
    assert.equal(key('ArrowLeft'), true);
    await frame();
    await frame(15);
    await frame(15);
    assert.equal(controls.dataset.padDirection, 'next');
    assert.deepEqual(steps, ['previous', 'next']);
    await frame();
    assert.equal(controls.dataset.padDirection, undefined);
    state.animate = true;
    await frame(15);
    await frame();
    await frame(5);
    await frame();
    await frame(4);
    await frame();
    await frame(14, 15);
    assert.deepEqual(steps, ['previous', 'next', 'animate', 'next', 'previous']);
    listeners.blur();
    assert.equal(test.polling(), false);
    listeners.focus();
    await frame(14);
    assert.equal(steps.length, 5, 'wait for neutral on focus return');
    await frame();
    test.document.activeElement = test.editor;
    await frame(15);
    assert.equal(steps.length, 5);
    test.document.activeElement = test.surface;
    await frame();
    await frame(14);
    assert.equal(steps.length, 6);
    pad.connected = false;
    listeners.gamepaddisconnected();
    assert.equal(test.polling(), false);
    assert.equal(controls.dataset.padDirection, undefined);
    pad.connected = true;
    pad.mapping = '';
    listeners.gamepadconnected();
    assert.equal(test.polling(), false, 'raw controllers require an explicit mapping');
    console.log('Presentation controls passed for keyboard, widgets, animation steps, held buttons, focus and disconnect.');
}
check().catch(error => { console.error(error); process.exitCode = 1; });
