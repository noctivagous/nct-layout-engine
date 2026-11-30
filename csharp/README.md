# C# port

`Nct.Layout` is a platform-independent .NET 10 library. Its source is organized into layers within one assembly:

- `Nct.Layout/GeometryKernel`: geometry, guidelines, attachments, box resolution, and constraint utilities.
- `Nct.Layout/Scaffolds`: reusable dynamic scaffolds, templates, and other layout helpers. `LineBuilder` accepts measured fragments and a caller-supplied available-space query; CSS rules remain in the browser layer.
- `Nct.Layout/Browser`: browser formatting rules, under the `Nct.Layout.Browser` namespace. See its [README](Nct.Layout/Browser/README.md) for supported behavior and limits.
- `Nct.Layout/Tree`: optional domain-neutral ordered tree management; the kernel does not depend on it.
- `Nct.Layout/Hosting`: host measurement, viewport integration, transforms, and other application-facing helpers.

The directories describe dependency boundaries, not separate assemblies. Existing non-browser types retain the `Nct.Layout` namespace and public APIs. Browser code can use the kernel and scaffolds; the kernel must not depend on browser formatting. The MAUI integration remains a separate platform adapter project.

Build with `dotnet build csharp/Nct.Layout/Nct.Layout.csproj` and run checks with `dotnet run --project csharp/ParityChecks/ParityChecks.csproj`. The solver supports linear equalities, not inequalities.
