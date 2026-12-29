# Hello fixture (M0 command-line capture)

This fixture was restored and built with the installed .NET SDK 10.0.405:

```sh
dotnet restore hello.fsproj
dotnet build -c Release --no-restore -v:diag -bl:build.binlog
```

The `Fsc` task invocation was extracted from the diagnostic log into
`../../reference-fsc-flags.txt` with these substitutions:

- output path -> `-o:{{OUT}}`
- intermediate reference assembly path -> `--refout:{{REFOUT}}`
- FSharp.Core reference -> `-r:{{FSHARP_CORE}}`
- generated AssemblyInfo inputs -> filtered by the harness (the real command passes
  `obj/Release/net10.0/<name>.AssemblyInfo.fs` and
  `obj/Release/net10.0/.NETCoreApp,Version=v10.0.AssemblyAttributes.fs`)
- project source list -> `{{SOURCES}}`

The fixtures build output and binlog are kept for provenance; `corpus/` is not part of
the Blood workspace build.
