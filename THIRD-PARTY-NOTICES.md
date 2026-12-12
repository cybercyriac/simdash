# Third-party notices

simdash itself is MIT-licensed (see [LICENSE](LICENSE)). The released `simdash.exe` is self-contained: it bundles the
components below. Their licenses are compatible with MIT, but they ask for their copyright notices to travel with the
software, so they are listed here.

## Fonts (SIL Open Font License 1.1)

The fonts in `src/SimDash/web/fonts/` (embedded in the exe and served to the phone) come from Google Fonts (Latin subset)
and stay under the **SIL Open Font License 1.1**, not MIT: Barlow Condensed, Chakra Petch, Exo 2, JetBrains Mono, Michroma,
Orbitron, Oswald, Oxanium, Rajdhani, Russo One, Saira Condensed, Sofia Sans Extra Condensed, Teko and Titillium Web.

Each font's copyright notice and the full license text are in
[src/SimDash/web/fonts/LICENSE.txt](src/SimDash/web/fonts/LICENSE.txt), which is also embedded in the exe
(`http://PC-IP:8080/fonts/LICENSE.txt`).

## NuGet packages (MIT)

| Package | Copyright | Used for |
|---|---|---|
| [QRCoder](https://github.com/Shane32/QRCoder) | Copyright (c) 2013-2025 Raffael Herrmann, Copyright (c) 2024-2025 Shane Krueger | QR codes |
| [Nefarius.ViGEm.Client](https://github.com/nefarius/ViGEm.NET) | Copyright (c) Nefarius Software Solutions e.U. 2017-2023 | Virtual gamepad (Windows) |
| [Vortice.Direct3D11, Vortice.DXGI, Vortice.DirectX, Vortice.Mathematics](https://github.com/amerkoleci/Vortice.Windows) | Copyright (c) Amer Koleci and Contributors | Screen capture for the mirror (Windows) |
| [SharpGen.Runtime, SharpGen.Runtime.COM](https://github.com/SharpGenTools/SharpGenTools) | (c) 2010-2017 Alexandre Mutel, 2017-2023 Jeremy Koritzinsky, 2023-2024 Amer Koleci | Used by Vortice |
| [.NET runtime and libraries](https://github.com/dotnet/runtime) (incl. System.Drawing.Common) | Copyright (c) .NET Foundation and Contributors | Runtime bundled in the self-contained exe; its own third-party notices: <https://github.com/dotnet/runtime/blob/main/THIRD-PARTY-NOTICES.TXT> |

All of them are under the MIT License:

```text
Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Trademarks

Car brand and model names used for the themes (BMW, Audi, Toyota, Honda, Mitsubishi and others) are trademarks of their
owners. simdash ships no brand logos; the themes are colour schemes named after the cars they match. simdash is not
affiliated with Kunos Simulazioni (Assetto Corsa), Custom Shaders Patch, Content Manager, OBS or No Hesi.

Development-only tools (puppeteer-core in `tools/`, xunit in `tests/`) are not part of the exe.
