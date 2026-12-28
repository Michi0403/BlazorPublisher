// Exercise the preview's source and project clocks without a browser or saved publication.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const web = path.resolve(__dirname, '../src/PublisherStudio.Web');
const js = fs.readFileSync(path.join(web, 'wwwroot/js/mediaStudioInterop.js'), 'utf8');
const razor = fs.readFileSync(path.join(web, 'Components/Editor/MediaStudio.razor'), 'utf8');
const start = js.indexOf('function videoTimeData(');
const end = js.indexOf('function updateVideoTimeReadout(', start);
assert.ok(start >= 0 && end > start);
class Element {
    style = { setProperty(name, value) { this[name] = value; } };
}
const clock = new Element(), marker = new Element(), source = new Element();
const elements = new Map([
    ['media-studio-sequence-time', clock],
    ['media-studio-sequence-playhead', marker],
    ['media-studio-video-current-time', source]
]);
for (const id of elements.keys()) assert.equal(razor.split('id="' + id + '"').length, 2, id);
const preview = vm.runInNewContext(js.slice(start, end) + '\n({setVideoPlayheadVisual,formatMediaTime})', {
    document: { getElementById: id => elements.get(id) }, HTMLElement: Element,
    publisherStudioDiagnostics: { report(_, error) { throw error; } }
});
const overlay = new Element();
overlay.dataset = { duration: '20', trimStart: '3', trimEnd: '13', segmentTimelineStart: '4',
    segmentSourceStart: '3', sequenceDuration: '10', segmentEffectiveRate: '2', playbackRate: '1' };
preview.setVideoPlayheadVisual(overlay, 7);
assert.equal(source.textContent, '0:07.0');
assert.equal(clock.textContent, '0:06.0');
assert.equal(marker.style.left, '60%');
assert.equal(overlay.style['--video-time-playhead'], '40%');
preview.setVideoPlayheadVisual(overlay, 0);
assert.equal(clock.textContent, '0:04.0');
delete overlay.dataset.segmentEffectiveRate;
preview.setVideoPlayheadVisual(overlay, 30);
assert.equal(clock.textContent, '0:10.0');
assert.equal(marker.style.left, '100%');
assert.equal(preview.formatMediaTime(59.99), '1:00.0');
assert.equal(preview.formatMediaTime(3599.99), '1:00:00.0');
elements.clear();
assert.equal(preview.setVideoPlayheadVisual(overlay, 7), 7);
console.log('Playhead clocks, speed, offsets, bounds, minute and hour rollover and detached display passed.');
