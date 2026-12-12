# Third-party notices

The package of the tray app ships the components below. Their versions are pinned in the
`packages.lock.json` files.

| Component | Version | License | Copyright |
| --- | --- | --- | --- |
| [SkiaSharp](https://github.com/mono/SkiaSharp) | 4.158.0 | MIT | Xamarin, Inc.; Microsoft Corporation |
| SkiaSharp.NativeAssets.Win32 | 4.158.0 | MIT, with the licenses of the native libraries it carries | Microsoft Corporation |
| System.Security.Cryptography.ProtectedData | 10.0.15 | MIT | .NET Foundation and Contributors |
| Windows App SDK (`Microsoft.WinUI.dll` and the projection and bootstrap files the window loads) | 2.7.0 | Microsoft Software License Terms for the Windows App SDK | Microsoft Corporation |

## SkiaSharp and its native libraries

SkiaSharp's native library bundles Skia, HarfBuzz, ANGLE, libwebp and others, each under its own
license. Their notices are in
[`third-party/SkiaSharp-NativeAssets-NOTICES.txt`](third-party/SkiaSharp-NativeAssets-NOTICES.txt),
copied unchanged from the package, and shipped beside the programs.

## MIT licenses

The same terms apply to SkiaSharp, SkiaSharp.NativeAssets.Win32 and System.Security.Cryptography.ProtectedData,
each with its own copyright line:

- SkiaSharp and SkiaSharp.NativeAssets.Win32: Copyright (c) 2015-2016 Xamarin, Inc.; Copyright (c)
  2017-2018 Microsoft Corporation.
- System.Security.Cryptography.ProtectedData: Copyright (c) .NET Foundation and Contributors.

> Permission is hereby granted, free of charge, to any person obtaining a copy of this software and
> associated documentation files (the "Software"), to deal in the Software without restriction,
> including without limitation the rights to use, copy, modify, merge, publish, distribute,
> sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is
> furnished to do so, subject to the following conditions:
>
> The above copyright notice and this permission notice shall be included in all copies or
> substantial portions of the Software.
>
> THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT
> NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND
> NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM,
> DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT
> OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

## Windows App SDK

The files of the Windows App SDK that the window process loads are redistributed under section 3 of
its license terms, which allows files that the NuGet package places with an application. The terms
are in the package (`license.txt`) and apply to those files. The runtimes themselves, .NET and the
Windows App Runtime, are installed on the PC and are not shipped.
