// javascript-diagnostics: guarded
// The generated non-modular script immediately before this file uses the vendor's public config API.
// Keep the registered browser value in this closure only. Never persist it or include it in diagnostics.
(() => {
    'use strict';
    try {
        const registered = globalThis.DevExpress?.config?.()?.licenseKey;
        if (typeof registered !== 'string' || !registered.trim()) {
            throw new Error('No DevExtreme browser registration followed the generated script.');
        }
        let checked = false;

        /** Check the shared runtime at first interactive use after component resources have initialized. */
        function ensureRegistration() {
            try {
                const runtime = globalThis.DevExpress;
                if (runtime.config().licenseKey !== registered) {
                    // A second integration can write its own configuration during Blazor initialization.
                    // Register only the original, unmodified public key from this build.
                    runtime.config({ licenseKey: registered });
                    if (runtime.config().licenseKey !== registered) {
                        throw new Error('Browser registration did not match after initialization.');
                    }
                    console.info('PublisherStudio restored its generated DevExtreme registration after a configuration change.');
                } else if (!checked) {
                    console.info('PublisherStudio verified its generated DevExtreme registration.');
                }
                checked = true;
            } catch {
                globalThis.publisherStudioJavaScriptDiagnostics.report('devextreme-license.verify',
                    new Error('Check the DevExtreme configuration after the component resources finish loading.'));
            }
        }
        globalThis.publisherStudioDevExtreme = Object.freeze({ ensureRegistration });
    } catch {
        globalThis.publisherStudioJavaScriptDiagnostics.report('devextreme-license.initialize',
            new Error('The public DevExtreme registration could not be read. Check the generated script and its load order.'));
    }
})();
