const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const source = fs.readFileSync(require('node:path').join(__dirname, '../src/PublisherStudio.Web/wwwroot/js/publisherInterop.js'), 'utf8');
const start = source.indexOf('function createControllerPopup(');
const end = source.indexOf('const publisherControllerStorageKey =', start);
assert.ok(start >= 0 && end > start);
const events = {}, saved = new Map(), pads = [];
const element = () => ({
    children: [], classList: { toggle() {} }, setAttribute() {}, remove() {},
    append(child) { this.children.push(child); this.lastChild = child; }
});
const env = {
    window: { addEventListener(name, callback) { events[name] = callback; } },
    navigator: { getGamepads: () => pads },
    document: {
        documentElement: { lang: 'en' }, hasFocus: () => true, body: element(), createElement: element,
        addEventListener(name, callback) { events[name] = callback; }
    },
    localStorage: {
        getItem: key => saved.get(key), setItem: (key, value) => saved.set(key, value), removeItem: key => saved.delete(key)
    }
};
const make = vm.runInNewContext(source.slice(start, end) + '\ncreateControllerWheel', env);
const wheel = make('test', { report(name, error) { throw error; } });
const pad = index => ({ index, id: 'pad' + index, mapping: 'standard', axes: [0,0,0,0], buttons: Array.from({ length: 17 }, () => ({ pressed: false })) });
let toggled = 0, context = 0;
const frame = (time, ...keys) => {
    pads[0].buttons.forEach((b, i) => { b.pressed = keys.includes(i); });
    return wheel.tick(wheel.read(), time, () => toggled++, () => context++);
};
assert.equal(wheel.read(), null);
pads.push(pad(0));
frame(0);
assert.equal(frame(1), false);
frame(10,9); frame(90); frame(95);
assert.equal(context, 1);
frame(100,9); frame(500,9,12); frame(510,12); frame(520);
assert.equal(toggled, 1);
frame(600,9); frame(1000,9,13); frame(1010,13); frame(1020);
frame(1030,0); frame(1040); frame(1050,1); frame(1060);
assert.equal(saved.size, 1);
frame(1070,1);
assert.ok(wheel.read().buttons[0].pressed);
assert.ok(!wheel.read().buttons[1].pressed);
frame(1080);
frame(1090,9); frame(1590,9,12); events.blur(); frame(1600);
assert.equal(toggled, 1);
pads.push(pad(1));
pads[1].buttons[1].pressed = true;
assert.ok(wheel.read().buttons[1].pressed);
assert.ok(wheel.busy());
pads.pop();
pads[0].buttons[1].pressed = true;
assert.ok(wheel.read().buttons[0].pressed);
console.log('Controller wheel passed tap, hold, swap, blur, device change and mapping restoration.');

pads.splice(0, pads.length, {...pad(3), mapping:'', axes:[0,0,-1,0,0,-1,0,0]});
frame(3000);
assert.equal(frame(3010),false,'resting analog triggers do not block Linux input');
pads[0].axes[7]=-1;
assert.equal(wheel.read().buttons[12].pressed,true,'raw Linux hat up');
pads[0].axes[7]=0; pads[0].axes[6]=1;
assert.equal(wheel.read().buttons[15].pressed,true,'raw Linux hat right');
console.log('Linux raw hat axes and neutral triggers passed.');

// Exercise the real popup coordinator separately from the input adapter's dialog stub.
const view = () => ({ hidden:true, getAttribute:()=> 'Controls', querySelector:()=>null });
const views = { '[data-pad-popup]':{}, '.pad-actions':view(), '.pad-navigation':view() };
let popup, cancellations = 0;
class Popup {
    constructor(owner, options) { popup = this; this.options = options; }
    option(name, value) { if (arguments.length === 2) this.options[name] = value; return this.options[name]; }
    show() { this.options.visible = true; this.options.onShown(); }
    hide() { this.options.visible = false; this.options.onHidden(); }
}
const createPopup = vm.runInNewContext(source.slice(start,source.indexOf('function createControllerWheel(',start))+'\ncreateControllerPopup', {
    DevExpress:{ui:{dxPopup:Popup}},document:{querySelector:key=>views[key]}
});
const surface = createPopup({ report(name, error) { throw error; } });
const cancel = () => { cancellations++; surface.hide(); };
for (const current of [surface.actions, surface.navigation, surface.actions]) {
    surface.show(current,cancel);
    assert.equal(surface.active(),current);
    assert.equal(current.hidden,false);
    surface.hide();
    assert.equal(surface.active(),null);
    assert.ok(surface.actions.hidden && surface.navigation.hidden);
}
assert.equal(cancellations,0);
surface.show(surface.actions,cancel);
popup.hide();
assert.equal(cancellations,1,'outside dismissal returns focus just once');
surface.show(surface.navigation,cancel);
popup.options.onHidden();
assert.equal(surface.active(),surface.navigation,'an old completion must not close a new view');
popup.option('visible',false);
assert.equal(surface.active(),null,'a lost callback cannot block future actions');
assert.equal(cancellations,2);
surface.show(surface.actions,cancel);
assert.equal(surface.active(),surface.actions);
surface.hide();
console.log('Controller popup passed repeated opens, external dismissal and stale visibility recovery.');
