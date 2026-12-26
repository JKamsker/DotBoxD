# DotBoxD.Cli

Local command that explains a plugin package or kernel module without running or installing it.

```sh
dotnet run --project tools/DotBoxD.Cli -c Release -- explain package.json --grant host.message.write --grant dotboxd.runtime.async
```

Run it with `--help` for the options and exit codes. See
[Explain a denied plugin](../../docs-site/src/content/docs/reference/explain-denials.md) for the output, the
JSON shape and the host API behind it.

It reads one file that you name. It never loads plugin assemblies, reads stdin, prompts, uses the network or
writes files. It is not published as a package.
