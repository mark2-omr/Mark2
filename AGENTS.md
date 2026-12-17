# AGENTS.md

Guidance for coding agents working in this repository.

## Overview

Mark2 is a mark recognition (OMR) web app. It is a Blazor WebAssembly app (`Mark2/Mark2.csproj`) that runs entirely in the browser and is deployed to GitHub Pages. Users load a layout (from a file or from `https://repository.mark2.org/<surveyId>.json`) and scanned images, run recognition, and download the results as a spreadsheet.

When the recognition is completed, all the images are shown in a gallery with small versions of their log images, which can be filtered by the images to check (errors, multiple marks, blank answers). The small versions are created together with the recognition. The log image itself is only created when an image is opened, or when the log images of all the images are saved as a ZIP file.

Image recognition runs in a pool of Web Workers (`Mark2Worker/Mark2Worker.csproj`, from the `blazorwebworker` template), one less than the logical processors by default (Parallelism in the advanced settings), each starting its own .NET runtime off the UI thread. Starting the runtimes takes several seconds, so `Pages/Index.razor` starts the pool in the background when the page opens (and again when the parallelism is changed, or on Start when no worker could start). The recognition can start as soon as the first worker is ready, and the others join it as they become ready. A small donut in the corner of the card shows how many workers are ready, and disappears when the startup is finished. Images are recognized in parallel. This is experimental (branch `experiment/web-worker`).

## Tech stack

- .NET 11 / Blazor WebAssembly, AOT + SIMD in Release builds
- MudBlazor 9 for UI
- SixLabors.ImageSharp 4 for image processing
- ClosedXML for reading layout spreadsheets and writing result spreadsheets
- mnist-12 from the ONNX Model Zoo for handwritten digit recognition, computed in C# (`Mark2Worker/Digits/`)
- Toolbelt.Blazor.PWA.Updater for the "Update now" bar shown when a new version is deployed (production only)

## Layout

The repository is managed by the `Mark2.slnx` solution at the root. Each project lives in its own `<ProjectName>/` directory at the root and is added to the solution with `dotnet sln Mark2.slnx add <ProjectName>/<ProjectName>.csproj`. Paths below `Mark2/` are relative to the app project.

| Path | Contents |
| --- | --- |
| `Mark2.slnx` | Solution file (all projects) |
| `Mark2/` | The Blazor WebAssembly app |
| `Mark2Worker/` | Razor class library run in a Web Worker: image recognition (paths below are relative to the repository root) |
| `Mark2Worker/WorkerMethods.cs` | `[JSExport]` entry points called from the app through `WebWorkerClient` |
| `Mark2Worker/Models/Item.cs` | Per-image processing: square detection, interpolation, mark / digit recognition, log images |
| `Mark2Worker/Digits/` | Handwritten digit recognition: `DigitReader.cs` finds the digit in an answer box (removes the frame, detects blank boxes), `DigitClassifier.cs` runs the model, and `README.md` describes the model and its license |
| `Mark2Worker/Models/*.cs` | Layout data model (`Page`, `Question`, `Area`, `Square`), `RecognitionResult`, and the JSON context for them |
| `Mark2Worker/WebWorkerPool.cs` | Pool of workers that runs calls in parallel on idle workers. Starts the first worker alone and the others two at a time in the background, retries a worker that fails to start, and leaves out the ones that still fail. Replaces a worker whose call fails or times out |
| `Mark2Worker/WebWorkerClient.cs`, `Mark2Worker/wwwroot/` | Worker startup and messaging (template code) |
| `Program.cs` | Host setup (localization, MudBlazor services) |
| `Pages/Index.razor` | The main (and only) page: UI and workflow |
| `Pages/Index.resx`, `Pages/Index.ja.resx` | UI strings (English / Japanese) |
| `Components/ResultGallery.razor` | Gallery of the results: filters, pager, thumbnails |
| `Components/LogImageDialog.razor` | Dialog with the log image of one image and its answers to check: zoom, download, moving to the other images |
| `Models/Survey.cs` | Layout loading, sending each image to the worker, export of the spreadsheet and of the ZIP file of the log images |
| `Models/JsBlobWriterStream.cs` | Stream that writes a large file to a Blob in JavaScript (`wwwroot/js/FileSaveAs.js`), to keep it out of the WebAssembly memory |
| `Models/ImageResult.cs` | Result of one image: answers, thumbnail, and the answers to check |
| `Models/*.cs` | Repository data model (`Repository`, `RepositoryPayload`) |
| `Layout/MainLayout.razor` | App layout |
| `wwwroot/` | Static assets, `index.html` (startup loading screen), service worker, JS |
| `.github/workflows/github-pages.yml` | Publish and deploy to GitHub Pages on push to `main` |

## Commands

```sh
dotnet build                                              # build all projects in Mark2.slnx (Debug)
dotnet run --project Mark2                                # dev server on http://localhost:5130
dotnet publish Mark2 -c Release -p GHPages=true -p GHPagesBase=/   # production build (needs wasm-tools)
```

There is no test project. Verify changes with `dotnet build` and, for UI or recognition changes, by running the app.

Release builds use AOT compilation and are slow; prefer Debug builds while iterating.

## Conventions

- Add user-facing strings to both `Mark2/Pages/Index.resx` and `Mark2/Pages/Index.ja.resx`, and use them through `IStringLocalizer` (`Loc["Key"]`).
- Use ImageSharp 4 APIs (e.g. `Color.ParseHex(...).ToPixel<Rgba32>()`; `Rgba32.ParseHex` no longer exists). Encode debug log images as RGB PNG so overlays keep their color on grayscale scans.
- ImageSharp 4 needs a Six Labors license key at build time: the `SixLaborsLicenseKey` environment variable (CI uses the `SIXLABORS_LICENSE_KEY` secret) or a local `sixlabors.lic` at the repository root (`Directory.Build.props` passes it to every project as `SixLaborsLicenseFile`). Never commit the key or `sixlabors.lic`.
- Only strings, primitives and `byte[]` cross the worker boundary. Pass models as JSON with the source-generated `WorkerJsonContext`, and keep image processing (ImageSharp) in `Mark2Worker`. JS functions of the main thread are not available in the worker.
- The answer of a question is a list of values. Both mark (type 1) and digit (type 2) questions use no values for a blank answer (gold in the spreadsheet) and several values for one to check (coral): all the marks found, or the two most probable digits. `-999;-999` is an image that failed.
- Keep the code style of the surrounding code (nullable enabled, implicit usings, collection expressions).

## Git and PRs

- Do not commit directly to `main`; create a branch and open a PR.
- Commit messages are short, imperative English sentences (e.g. `Update MudBlazor from 8.15.0 to 9.11.0`), with details in the body when useful.
- Pushing to `main` deploys to production (GitHub Pages).
