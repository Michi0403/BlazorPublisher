# Third-party notices

PublisherStudio uses the following third-party components. Their own license terms continue to apply.

## DevExpress

- **DevExpress Blazor 26.2.3** and **DevExpress Blazor RichEdit 26.2.3** — commercial DevExpress components.
- **DevExpress ASP.NET Core Spreadsheet 26.2.3**, **DevExtreme 26.2.3**, and the Spreadsheet browser package — commercial DevExpress components and browser resources.
- **DevExtreme predefined VectorMap data** (`world.js`, `africa.js`, `canada.js`, `eurasia.js`, `europe.js`, and `usa.js`) — geographic data supplied inside the licensed DevExtreme browser package. DevExpress documents these maps as converted from a free map-data provider; the DevExtreme distribution terms still apply to the packaged scripts.

An appropriately licensed DevExpress development environment is required for the maintained DevExpress-based build. The current repository restores .NET packages from NuGet.org (and the LocalGPT wire-protocol package from its explicit local cache); browser packages are restored through npm according to `package-lock.json`. The official DevExpress license-generation tooling creates the public/runtime key from the licensed build identity. The private DevExpress developer license and `node_modules` are not redistributed in the source ZIP or end-user installation. A licensed build copies the required redistributable browser files and generated public runtime key into the published application's local `wwwroot/vendor` directory for offline runtime use and self-contained HTML export, subject to DevExpress's own terms.

## Browser-side open-source libraries

- **jQuery 3.7.1** — MIT License. Required by the DevExpress ASP.NET Core Spreadsheet integration.
- **html2canvas 1.4.1** — MIT License. Used to rasterize publication pages for PNG/JPEG export.
- **JsBarcode 3.12.1** — MIT License. Used for common linear barcode formats.
- **qrcode-generator 1.4.4** — MIT License. Used for QR Code generation.

The license or notice files for directly vendored open-source scripts are stored beside those scripts where applicable. The surrounding PublisherStudio source retains its own project license.

## Optional external FFmpeg executable

PublisherStudio can invoke a separately installed FFmpeg executable for local media conversion. FFmpeg is **not bundled or redistributed** with PublisherStudio. FFmpeg is normally licensed under LGPL 2.1-or-later, while optional GPL components can make a particular build GPL; codec and patent obligations also depend on the selected build and distribution. The user or distributor is responsible for installing and licensing an appropriate FFmpeg build. See the official FFmpeg legal and download pages.

## Release-documentation PDF tooling

- **PDFsharp 6.2.4** — MIT license. Used by the synchronized `LocalGPT.ReleasePackaging` .NET build tool to merge bounded browser-rendered documentation PDF chunks cross-platform.
- **qpdf** — Apache-2.0 license. Optional external build-time PDF optimizer when installed; not bundled with PublisherStudio.
- **Ghostscript** — AGPL-3.0-or-later. Optional external build-time PDF optimizer when installed; not bundled with PublisherStudio. The normal browser-chunk/PDFsharp merge path does not require it.

## Installing external tools and exporting websites

Setup installs FFmpeg only on explicit request with `--install-ffmpeg`. Review the license and build configuration of the executable you choose. See https://ffmpeg.org/legal.html.

Exported websites may contain DevExtreme browser resources. The project license covers project-owned code. Review https://www.devexpress.com/support/eulas/devextreme.xml before distributing an export or reusing its components. A runtime key does not grant a development license.

## Browser library license texts

### jQuery 3.7.1

Copyright OpenJS Foundation and other contributors, https://openjsf.org/

Permission is hereby granted, free of charge, to any person obtaining
a copy of this software and associated documentation files (the
"Software"), to deal in the Software without restriction, including
without limitation the rights to use, copy, modify, merge, publish,
distribute, sublicense, and/or sell copies of the Software, and to
permit persons to whom the Software is furnished to do so, subject to
the following conditions:

The above copyright notice and this permission notice shall be
included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND,
EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND
NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE
LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION
OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION
WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

### html2canvas 1.4.1

Copyright (c) 2012 Niklas von Hertzen

Permission is hereby granted, free of charge, to any person
obtaining a copy of this software and associated documentation
files (the "Software"), to deal in the Software without
restriction, including without limitation the rights to use,
copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the
Software is furnished to do so, subject to the following
conditions:

The above copyright notice and this permission notice shall be
included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND,
EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES
OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND
NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT
HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY,
WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING
FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR
OTHER DEALINGS IN THE SOFTWARE.

### JsBarcode 3.12.1

Copyright (c) 2016 Johan Lindell (johan@lindell.me)

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

### QR Code Generator for JavaScript

Copyright (c) 2009 Kazuhiko Arase
Source: wwwroot/js/vendor/qrcode-generator.js (MIT banner retained in source)
The following is the standard MIT permission/disclaimer text:

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL
THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING
FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER
DEALINGS IN THE SOFTWARE.
