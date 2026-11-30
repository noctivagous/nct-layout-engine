# C# port

`Nct.Layout` is a platform-independent .NET 9 library. It includes a `ViewportAdapter<TElement>` that applies host results through an `IViewportSurface<TElement>` implemented by the platform host, including scroll positions, transforms, hit testing, and wireframe geometry. Concrete toolkit integrations remain to be implemented. The solver supports linear equalities, not inequalities. The web and Godot ports remain the reference for those features.

Build with `dotnet build csharp/Nct.Layout/Nct.Layout.csproj`.
