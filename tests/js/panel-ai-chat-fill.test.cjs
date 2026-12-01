const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const test = require('node:test');
const vm = require('node:vm');

const source = fs.readFileSync(path.resolve(__dirname, '../../src/PublisherStudio.Web/wwwroot/js/publisherInterop.js'), 'utf8');
const copy = source.slice(source.indexOf('function copyComputedStyles('), source.indexOf('function cleanPageClone('));

class ExportElement {
    constructor({ insideChatView = false, containsChatView = false, panelView = false, style = '' } = {}) {
        this.insideChatView = insideChatView;
        this.containsChatView = containsChatView;
        this.panelView = panelView;
        this.style = style;
        this.children = [];
    }

    closest(selector) {
        assert.equal(selector, '.panel-fill-chat-view');
        return this.insideChatView ? this : null;
    }

    matches(selector) {
        assert.match(selector, /publication-panel-viewport:has/);
        return this.containsChatView;
    }

    hasAttribute(name) {
        return name === 'data-panel-view' && this.panelView;
    }

    getAttribute(name) {
        assert.equal(name, 'style');
        return this.style;
    }

    setAttribute(name, value) {
        assert.equal(name, 'style');
        this.style = value;
    }
}

const computed = {
    width: '320px',
    height: '480px',
    'min-height': '32px',
    'max-width': '480px',
    'grid-template-rows': '48px 432px',
    display: 'none',
    color: 'rgb(30, 40, 50)',
};
const copyComputedStyles = vm.runInNewContext(copy + '\ncopyComputedStyles;', {
    Element: ExportElement,
    getComputedStyle: () => ({ getPropertyValue: name => computed[name] || '' }),
    normalizeCssColorFunctions: value => value,
    publisherStudioDiagnostics: { report() {} },
});

test('interactive fixed panel and its AI Chat keep authored sizes', () => {
    const panel = new ExportElement({ containsChatView: true });
    const chatView = new ExportElement({ insideChatView: true, panelView: true });
    panel.children.push(chatView);
    chatView.children.push(new ExportElement({ insideChatView: true }));

    const panelClone = new ExportElement();
    const viewClone = new ExportElement();
    const chatClone = new ExportElement({ style: 'width:100%;height:100%' });
    panelClone.children.push(viewClone);
    viewClone.children.push(chatClone);

    copyComputedStyles(panel, panelClone, true);

    for (const element of [panelClone, viewClone, chatClone]) {
        assert.doesNotMatch(element.style, /(?:width|height):\d+px|grid-template-rows:/);
        assert.match(element.style, /color:rgb/);
    }
    assert.doesNotMatch(viewClone.style, /display:/);
    assert.match(chatClone.style, /width:100%;height:100%/);
});

test('print and unrelated interactive content keep computed sizes', () => {
    const print = new ExportElement();
    const unrelated = new ExportElement();
    copyComputedStyles(new ExportElement({ containsChatView: true }), print);
    copyComputedStyles(new ExportElement(), unrelated, true);
    for (const element of [print, unrelated]) {
        assert.match(element.style, /width:320px;height:480px/);
        assert.match(element.style, /grid-template-rows:48px 432px/);
    }
});
