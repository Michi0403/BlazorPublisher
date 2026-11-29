'use strict';
const fs = require('fs');
const vm = require('vm');
const assert = require('node:assert/strict');
const path = require('node:path');
const { test } = require('node:test');
const prefix = 'publisherstudio';
const file = path.join(__dirname, '../..', 'docs/templates/publisherstudio/public/main.js');
{
 const source = fs.readFileSync(file,'utf8');
 const start = source.indexOf('function installKawaiiTouchScratchToggle() {');
 const end = source.indexOf('function installKawaiiTearInteraction() {');
 assert.ok(start>=0 && end>start);
 const classes = new Set();const listeners={};let button;
 const ctx={
  window:{matchMedia(){return {matches:true}}},
  prefersReducedMotion(){return false},
  document:{documentElement:{classList:{contains:x=>classes.has(x),toggle(x){if(classes.has(x)){classes.delete(x);return false}classes.add(x);return true}}},
   querySelector(){return button||null},createElement(tag){assert.equal(tag,'button');return {setAttribute(n,v){this[n]=v},addEventListener(n,fn){listeners[n]=fn},type:'',className:'',textContent:''}},body:{appendChild(x){button=x}}},
  kawaiiTearSession:null,removeKawaiiTouchPaw(){}
 };
 vm.createContext(ctx);
 vm.runInContext(source.slice(start,end),ctx);
 ctx.installKawaiiTouchScratchToggle();
 assert.ok(button, 'toggle exists');assert.equal(button['aria-pressed'],'false');
 listeners.click();assert.equal(button['aria-pressed'],'true');assert.ok(classes.has(prefix+'-touch-scratch-active'));
 listeners.click();assert.equal(button['aria-pressed'],'false');assert.ok(!classes.has(prefix+'-touch-scratch-active'));
 console.log(prefix+': mobile mode toggling passed');
}

test('Mermaid keeps the authored source until the SVG is ready and continues after a failed diagram', async t => {
  const renderer = fs.readFileSync(path.join(path.dirname(file), 'mermaid-layout.js'), 'utf8');
  const diagrams = ['graph TD; A-->B', 'broken source', 'graph TD; C-->D'].map(textContent => ({
    textContent, innerHTML: textContent, dataset: {}
  }));
  const calls = [];
  const errors = t.mock.method(console, 'error', () => {});
  const mockMermaid = {
    initialize(options) {
      assert.equal(options.flowchart.htmlLabels, true);
      assert.equal(options.startOnLoad, false);
    },
    async render(id, source) {
      const index = calls.length;
      calls.push(source);
      assert.equal(diagrams[index].innerHTML, source);
      if (index === 1) throw new Error('fixture render error');
      return { svg: '<svg id="' + id + '"></svg>' };
    }
  };
  const moduleUrl = 'data:text/javascript,' + encodeURIComponent('export default globalThis.publisherStudioMermaidTest');
  const originalDocument = globalThis.document;
  globalThis.publisherStudioMermaidTest = mockMermaid;
  globalThis.document = {
    querySelector: () => ({ dataset: { docsMermaid: moduleUrl }, src: 'file:///mermaid-layout.js' }),
    querySelectorAll: () => diagrams,
    documentElement: { dataset: {} },
    fonts: { ready: Promise.resolve() }
  };

  try {
    await import('data:text/javascript,' + encodeURIComponent(renderer));
    assert.deepEqual(calls, diagrams.map(diagram => diagram.textContent));
    assert.match(diagrams[0].innerHTML, /docs-diagram-0/);
    assert.equal(diagrams[0].dataset.docsMermaidRendered, 'true');
    assert.equal(diagrams[1].innerHTML, 'broken source');
    assert.equal(diagrams[1].dataset.docsMermaidRendered, undefined);
    assert.equal(diagrams[2].dataset.docsMermaidRendered, 'true');
    assert.equal(errors.mock.callCount(), 1);
  } finally {
    globalThis.document = originalDocument;
    delete globalThis.publisherStudioMermaidTest;
  }
});
