# PublisherStudio 5.0.9

## AI Chat preview verification

- [ ] Verify the editor and Div Studio open AI Chat through their visible controls.
- [ ] Verify the message area uses the available preview height and remains scrollable above the input.
- [ ] Verify AI Chat updates when the provider settings change and check long replies render safely.
- [ ] Verify AI Chat can receive a reply through the paired LocalGPT connection.
- [ ] Verify independent provider credentials and the exported site's backend in a configured environment.

## Changes

- Rebuild the live preview when its AI Chat provider settings change.
- Keep the message list scrollable within the preview, with the input anchored below it.
- Render plain-text messages and escaped characters without inserting untrusted HTML.
