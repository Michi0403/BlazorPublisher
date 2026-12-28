// Run the actual input adapter with deterministic frames, without touching an application profile.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');
const local = process.argv[2] === '--localgpt';
const source = fs.readFileSync(local
    ? path.join(process.argv[3], 'src/LocalGPT/wwwroot/js/localgpt-context-menu.js')
    : path.join(__dirname, '../src/PublisherStudio.Web/wwwroot/js/publisherInterop.js'), 'utf8');
const start = source.indexOf('function createPadActions(');
const end = source.indexOf(local ? 'const controllerStorageKey =' : 'const publisherControllerStorageKey =', start);
assert.ok(start > 0 && end > start);

const events = {}, pointers = [];
const listen = (name, fn) => { if (name === 'pointerdown') pointers.push(fn); events[name] = fn; };
const labels = ['Choose','Back','Browse','Direct','Cursor','Actions','Close','Context','Navigation','Next','Duplicate'];
let presses = 0;
function element(x = 0, y = 0) {
    return {
        dataset: {}, style: {}, children: [], tabIndex: 0, isConnected: true,
        setAttribute(name) { this[name] = true; }, removeAttribute(name) { delete this[name]; },
        append(...nodes) { this.children.push(...nodes); }, replaceChildren(...nodes) { this.children = nodes; },
        getBoundingClientRect() { return { left: x, top: y, width: 40, height: 40, bottom: y + 40 }; },
        getClientRects() { return [this.getBoundingClientRect()]; }, scrollIntoView() {},
        remove() { this.isConnected = false; },
        focus() { document.activeElement = this; }, click() { presses++; },
        closest: () => null, matches: () => true, addEventListener: listen
    };
}
const a = element(), b = element(120, 0), c = element(5, 80);
const prompts = element(), choices = element(), navigation = element(), actions = element();
if (!local) choices.children = ['Context', 'Cursor', 'Direct', 'Navigation', 'Close'].map(padAction => ({
    ...element(), dataset: { padAction }, querySelector: () => element()
}));
actions.querySelectorAll = selector => selector === '[data-pad-action]' ? choices.children :
    labels.map(textContent => ({ textContent, dataset: { padLabel: textContent } }));
actions.querySelector = selector => selector === '.pad-choices' ? choices : element();
actions.showModal = () => { actions.open = true; choices.children[0].focus(); };
actions.close = () => { actions.open = false; };
actions.contains = el => choices.children.includes(el);
const document = {
    hasFocus: () => true, activeElement: a, body: element(), documentElement: element(),
    querySelector: key => ({ 'dialog.pad-actions': actions, 'dialog.pad-navigation': navigation, '.pad-prompts': prompts })[key],
    querySelectorAll: key => key.startsWith('dialog') ? [] : [a, b, c],
    createElement: () => element(), addEventListener: listen
};
let paw, pulses = 0;
document.body.appendChild = el => { paw = el; pulses++; };
const make = vm.runInNewContext(source.slice(start, end) + '\ncreatePadActions', {
    document, innerWidth: 1008, innerHeight: 650, publisherControllerState: {}, window: { addEventListener: listen }, getComputedStyle: () => ({ visibility: 'visible' })
});
const pad = { buttons: Array.from({ length: 17 }, () => ({})), axes: [0,0], index: 0,
    mapping: 'standard', physical: Array.from({ length: 17 }, (_, i) => i) };
const wheel = { read: () => pad, busy: () => false, dismiss() {} };
wheel.surface = {
    actions, navigation, active: () => actions.open ? actions : null,
    show: view => view.showModal(), hide: () => actions.close()
};
let selected = false, back = 0, cursor = false, snapped, switched = 0, contexts = 0;
const input = make(wheel, { report(name, error) { throw error; } }, {
    toggle() { switched++; cursor = !cursor; }, context() { contexts++; return true; },
    editor: el => el.editing, back: () => { back++; }, cursor: () => cursor, snap: el => { snapped = el; },
    target: () => document.activeElement, point: () => ({ clientX: 1007, clientY: 3 }),
    screen: () => ({ scope: 'Direct', actions: [], hints: selected ? [['Duplicate', 2]] : [['Choose', 0]] })
});
function frame(time, ...keys) {
    pad.buttons.forEach((v, i) => { v.pressed = keys.includes(i); });
    return input.consume(pad, time, false);
}
frame(0, 0); frame(1); frame(2);
assert.equal(presses, 0, 'neutral required at connection');
assert.equal(pulses, 0, 'wait for neutral before showing badges');
frame(3, 13); frame(4, 13);
assert.equal(document.activeElement, c, 'down follows geometry, not DOM order');
frame(5); frame(6, 0); frame(7, 0); frame(8);
assert.equal(presses, 1, 'select once per press');
assert.equal(pulses, 2, 'holding a direction or button must not flood feedback');
assert.equal(paw.dataset.badge, 'A');
frame(9, 1); frame(10, 1); frame(11);
assert.equal(back, 1);
pad.physical[0] = 1; pad.physical[1] = 0;
frame(120);
assert.equal(prompts.children[0].children[0].textContent, 'B');
pad.layout = 'sony'; frame(240);
assert.equal(prompts.children[0].children[0].textContent, '○');
pad.layout = 'nintendo'; frame(360);
assert.equal(prompts.children[0].children[0].textContent, 'A');
pad.mapping = ''; selected = true; frame(480);
assert.equal(prompts.children[0].children[0].textContent, 'B2');
assert.equal(prompts.children[0].children[1], 'Duplicate');
input.open();
assert.ok(actions.open && prompts.hidden);
frame(490, 0); frame(491); frame(492, 1); frame(493, 1); frame(494);
assert.equal(actions.open, false);
assert.equal(document.activeElement, c);
assert.equal(presses, 1);
assert.equal(back, 1, 'cancel must not reach host');
const primary = { isTrusted: true, isPrimary: true, button: 0, target: a, clientX: 24, clientY: 200 };
const beforePointer = pulses;
pointers.forEach(fn => fn({ ...primary, isTrusted: false }));
pointers.forEach(fn => fn({ ...primary, target: { closest: () => true } }));
assert.equal(pulses, beforePointer, 'ignore synthetic presses and editing fields');
pointers.forEach(fn => fn(primary));
assert.equal(pulses, beforePointer + 1);
assert.equal(paw.dataset.badge, undefined, 'a Steam mouse click cannot identify a physical trigger');
assert.equal(paw.className, 'pad-press-paw');
assert.ok(paw['aria-hidden']);
events.animationend();
assert.equal(paw.isConnected, false);
assert.ok(prompts.hidden);
assert.equal(document.documentElement.dataset.padActive, undefined);
frame(510, 0); input.consume(pad, 511, true);
assert.ok(prompts.hidden);
cursor = true;
pad.mapping = 'standard';
pad.layout = 'xbox';
frame(512); frame(514, 12); frame(516);
assert.equal(snapped, a, 'D-pad snaps cursor to the control above');
frame(518, 7);
assert.equal(paw.dataset.badge, 'RT');
assert.ok(parseInt(paw.style.left) < 950 && parseInt(paw.style.top) >= 20);
const trigger = paw;
frame(520); frame(522, 0);
assert.equal(trigger.isConnected, false, 'replace the previous paw');
assert.equal(paw.dataset.badge, 'B', 'show the swapped physical label');
events.animationcancel();
assert.equal(paw.isConnected, false);
frame(525); frame(530,3); frame(540,3); frame(550);
assert.equal(switched, 1, 'Y cycles the mode once, without stealing the editor action');
assert.equal(cursor, false);
input.contextual();
assert.equal(contexts,1);
assert.ok(!actions.open, 'handled context does not open a second overlay');
a.focus();
const arrow = {target:a, isTrusted:true, key:'ArrowDown', preventDefault(){ this.consumed = true; }, stopImmediatePropagation(){}};
events.keydown(arrow);
assert.ok(arrow.consumed);
assert.equal(document.activeElement,c,'Steam arrow fallback moves the highlight');
a.editing = true;
events.keydown({...arrow, consumed:false, preventDefault(){ assert.fail('editing keys must stay native'); }});
a.editing = false;
frame(560,10); frame(561);
assert.ok(actions.open, 'L3 defaults to actions');
frame(565,1); frame(570);
assert.equal(actions.open, false);
if (!local) {
    const home = element(80), insert = element(155), disabled = element(155, 50);
    const command = element(205, 50), quick = element(160, 110), other = element(620, 110), stage = element(640, 200);
    home.matches = () => false;
    disabled.closest = () => true;
    command.closest = selector => selector === '[role="toolbar"]';
    for (const item of [quick, other]) item.closest = selector => selector === '.publisher-quick-insert';
    stage.contains = el => el === stage;
    const ribbon = {
        ...element(), contains: el => [home, insert, command].includes(el),
        querySelectorAll: selector => selector === '[role="tab"]' ? [home, insert] : [disabled, command]
    };
    const startStep = source.indexOf('function publisherRibbonStep(');
    const step = vm.runInNewContext(source.slice(startStep, source.indexOf('function padCanvas()', startStep)) + '\npublisherRibbonStep', {
        padCanvas: () => true, innerHeight: 650, publisherControllerState: { x: 640 },
        getComputedStyle: () => ({ visibility: 'visible' }),
        publisherStudioDiagnostics: { report(name, error) { throw error; } },
        document: { ...document, querySelector: key => key === '.publication-ribbon' ? ribbon : null,
            querySelectorAll: () => [quick, other], getElementById: () => stage }
    });
    assert.equal(step(null, stage, true), insert);
    assert.equal(step('left', insert), home);
    assert.equal(step('right', home), insert);
    let at = insert;
    for (const next of [command, quick, stage]) assert.equal(at = step('down', at), next);
    for (const next of [quick, command, insert]) assert.equal(at = step('up', at), next);
    assert.equal(step('up', insert), stage);
    assert.equal(step('down', stage), insert);
    assert.equal(step('down', element()), null, 'non-ribbon controls retain geometric routing');
}
console.log('Controller tests passed for focus, cursor, input handoff, remapping, paw feedback and modal return' + (local ? '.' : ', including ribbon rows.'));
