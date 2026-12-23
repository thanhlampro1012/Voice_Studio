# Third-Party Notices — Voice Studio

Voice Studio is local-first offline Windows software targeting `.NET 10 LTS` (`win-x64`). Below is the verified dependency, asset, and license inventory synchronized with `sbom.spdx.json` (`0.10.0-rc.1`).

## Production Runtime Dependencies

| Package / Component | Version | License | Source / Notes |
|---|---|---|---|
| `NAudio.Wasapi` | `3.3.0` | MIT | https://github.com/naudio/NAudio (direct NuGet pin) |
| `NAudio.Core` | `3.3.0` | MIT | Transitive dependency of `NAudio.Wasapi` |
| `System.Numerics.Tensors` | `9.0.0` | MIT | Transitive dependency of `NAudio.Core` |
| `.NET 10 Runtime & WPF` | `10.0.16` (bundled in Standalone ZIP; OS-installed in Lite ZIP) | MIT | https://dotnet.microsoft.com/ |

## First-Party Synthesized Assets (Shipped in Release ZIPs)

| Asset | Provenance | License | Notes |
|---|---|---|---|
| `assets/sounds/{chime,clap,beep}.wav` | `SoundboardSynthesizer.cs` + `assets/sounds/PROVENANCE.md` | CC0-1.0 | 100% mathematically synthesized original clips |
| `assets/icons/voicestudio.ico` | `assets/icons/PROVENANCE.md` | CC0-1.0 | Squirrel face drawn by `VoiceFace.cs` |

## Fonts (Embedded in `VoiceStudio.App.dll`)

| Font | License | Source |
|---|---|---|
| Paytone One | SIL OFL 1.1 (`src/VoiceStudio.App/Fonts/PaytoneOne-OFL.txt`) | https://github.com/google/fonts/tree/main/ofl/paytoneone |
| K2D Regular, SemiBold | SIL OFL 1.1 (`src/VoiceStudio.App/Fonts/K2D-OFL.txt`) | https://github.com/google/fonts/tree/main/ofl/k2d |

## Development & Test-Only Dependencies (Not Shipped in Release ZIPs)

| Package / Component | Version | License | Role |
|---|---|---|---|
| `Microsoft.NET.Test.Sdk` | `18.13.0` | MIT | Test host runner |
| `xunit` | `2.9.3` | Apache-2.0 | Unit and contract test framework |
| `xunit.runner.visualstudio` | `3.1.5` | Apache-2.0 | Visual Studio / `dotnet test` adapter |

## External Optional Software (Not Bundled)

- **Virtual Audio Cable** (e.g., VB-CABLE): Third-party signed driver installed separately by the user from the vendor's official website if virtual microphone routing is desired. Voice Studio does not redistribute third-party kernel drivers.

---

### MIT License Summary (NAudio / .NET)
Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, subject to inclusion of the copyright notice and permission notice.

### Apache License 2.0 Summary (xUnit)
Licensed under the Apache License, Version 2.0. You may obtain a copy of the License at http://www.apache.org/licenses/LICENSE-2.0.
