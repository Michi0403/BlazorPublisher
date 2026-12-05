import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import test from 'node:test';
import vm from 'node:vm';

const source = await readFile(new URL('../../src/PublisherStudio.Web/wwwroot/js/publisherInterop.js', import.meta.url), 'utf8');
const selector = source.slice(source.indexOf('async function canDecodeWebsiteVideo('), source.indexOf('async function optimizeSingleFileMedia('));
const mediaWait = source.slice(source.indexOf('function waitForStructuredMedia('), source.indexOf('async function structuredTranscodeVideo('));
const select = vm.compileFunction(selector + mediaWait + '\nreturn selectWebsiteVideo;', [
    'document', 'URL', 'publisherStudioDiagnostics', 'structuredTranscodeVideo', 'setTimeout', 'clearTimeout'
]);

function createFixture(decodable, converted = null) {
    const urls = new Map();
    const warnings = [];
    let conversions = 0;
    const run = select({
        createElement(tag) {
            assert.equal(tag, 'video');
            return new class extends EventTarget {
                set src(url) {
                    const playable = decodable.has(urls.get(url));
                    this.videoWidth = this.videoHeight = playable ? 16 : 0;
                    this.dispatchEvent(new Event(playable ? 'loadeddata' : 'error'));
                }
                removeAttribute(name) { assert.equal(name, 'src'); }
                load() {}
            }();
        }
    }, {
        createObjectURL(blob) {
            const url = globalThis.URL.createObjectURL(blob);
            urls.set(url, blob);
            return url;
        },
        revokeObjectURL(url) {
            assert.ok(urls.delete(url));
            globalThis.URL.revokeObjectURL(url);
        }
    }, { report() {} }, () => {
        conversions++;
        return converted;
    }, setTimeout, clearTimeout);
    return {
        warnings,
        async run(original, videoMode) {
            const result = await run(original, { videoMode, keepVideoFallback: false }, warnings);
            assert.equal(urls.size, 0);
            return result;
        },
        get conversions() { return conversions; }
    };
}

test('compatible export keeps a WebM only after decoding the first frame', async () => {
    const original = new Blob(['fixture'], { type: 'video/webm' });
    const good = createFixture(new Set([original]));
    assert.equal(await good.run(original, 'compatible'), original);
    assert.deepEqual(good.warnings, []);
    assert.equal(good.conversions, 0);

    const bad = createFixture(new Set());
    assert.equal(await bad.run(original, 'compatible'), original);
    assert.match(bad.warnings[0], /could not decode a frame/);
    assert.equal(bad.conversions, 0);
});

test('export accepts a decoded WebM conversion and retains the original after a failed decode', async () => {
    const original = new Blob(['source fixture'], { type: 'video/quicktime' });
    const webm = new Blob(['fixture'], { type: 'video/webm' });
    const good = createFixture(new Set([original, webm]), webm);
    assert.equal(await good.run(original, 'compatible'), webm);
    assert.deepEqual(good.warnings, []);
    assert.equal(good.conversions, 1);

    const bad = createFixture(new Set([original]), webm);
    assert.equal(await bad.run(original, 'webm'), original);
    assert.match(bad.warnings[0], /could not produce a decodable WebM/);
    assert.equal(bad.conversions, 1);
});
