window.BENCHMARK_DATA = {
  "lastUpdate": 1798465132361,
  "repoUrl": "https://github.com/JKamsker/DotBoxD",
  "entries": {
    "DotBoxD.Services Benchmarks": [
      {
        "commit": {
          "author": {
            "name": "Jonas Kamsker",
            "username": "JKamsker",
            "email": "11245306+JKamsker@users.noreply.github.com"
          },
          "committer": {
            "name": "GitHub",
            "username": "web-flow",
            "email": "noreply@github.com"
          },
          "id": "86486247e0564bb27b4304011d2189f3e6c4825d",
          "message": "Add coverage, mutation, banned API, and CodeQL gates\n\nAdd coverage threshold ratchets, focused mutation-test workflows, banned API policy enforcement, and CodeQL workflow guards.\\n\\nThe PR also documents the current coverage and mutation score quality signals, clarifies the conservative Cobertura branch merge behavior, and adds regression coverage for the banned API scanner.\\n\\nClose #484\\nClose #485\\nClose #486\\nClose #487",
          "timestamp": "2026-07-05T15:12:22Z",
          "url": "https://github.com/JKamsker/DotBoxD/commit/86486247e0564bb27b4304011d2189f3e6c4825d"
        },
        "date": 1783317424780,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.ParseFrameOnly",
            "value": 18.1087949971358,
            "unit": "ns",
            "range": "± 0.01992487648359383"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.FrameRequest",
            "value": 479.39742437998456,
            "unit": "ns",
            "range": "± 1.838540984450466"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.DeserializeArgument",
            "value": 167.31126817067465,
            "unit": "ns",
            "range": "± 1.6772558670050566"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: False)",
            "value": 11793.945170084635,
            "unit": "ns",
            "range": "± 3502.096575742949"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: True)",
            "value": 13209.083485921225,
            "unit": "ns",
            "range": "± 4890.49663607949"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.SingleStreamUpload",
            "value": 19.113140831391018,
            "unit": "ns",
            "range": "± 0.15473545849371995"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.TwoStreamUpload",
            "value": 35.357672403256096,
            "unit": "ns",
            "range": "± 0.13174071140868482"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.RegisterPlayerFlow",
            "value": 19.02457983295123,
            "unit": "ns",
            "range": "± 0.013588114261004059"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.GetPlayerStateFlow",
            "value": 13.36592365304629,
            "unit": "ns",
            "range": "± 0.02435758927496935"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MovePlayerFlow",
            "value": 27.218445787827175,
            "unit": "ns",
            "range": "± 0.13688233922912385"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.PerformActionFlow",
            "value": 20.367484509944916,
            "unit": "ns",
            "range": "± 0.02285367598521379"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MissingPlayerFailureFlow",
            "value": 11.926076595981916,
            "unit": "ns",
            "range": "± 0.16298506029487578"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.VoidHeartbeatFlow",
            "value": 5.466585809985797,
            "unit": "ns",
            "range": "± 0.0015800655627596528"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.FullGameplaySessionFlow",
            "value": 104.65431296825409,
            "unit": "ns",
            "range": "± 0.1906115943827986"
          }
        ]
      },
      {
        "commit": {
          "author": {
            "name": "Jonas Kamsker",
            "username": "JKamsker",
            "email": "11245306+JKamsker@users.noreply.github.com"
          },
          "committer": {
            "name": "GitHub",
            "username": "web-flow",
            "email": "noreply@github.com"
          },
          "id": "442b5e633b4318f70dabec01290e6ba59f590bb1",
          "message": "Merge pull request #811 from JKamsker/codex/value-receiver-host-bindings\n\nSupport class-level host bindings on SDK value objects",
          "timestamp": "2026-07-13T07:37:01Z",
          "url": "https://github.com/JKamsker/DotBoxD/commit/442b5e633b4318f70dabec01290e6ba59f590bb1"
        },
        "date": 1783929456653,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.ParseFrameOnly",
            "value": 13.600473049614164,
            "unit": "ns",
            "range": "± 0.023454602872521026"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.FrameRequest",
            "value": 484.683878686693,
            "unit": "ns",
            "range": "± 2.4177409552749856"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.DeserializeArgument",
            "value": 158.46417371431986,
            "unit": "ns",
            "range": "± 0.6311081308892236"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: False)",
            "value": 12189.119665527343,
            "unit": "ns",
            "range": "± 1420.8806957965214"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: True)",
            "value": 9521.972216796876,
            "unit": "ns",
            "range": "± 1155.1616160402616"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 10)",
            "value": 1123065.2953125,
            "unit": "ns",
            "range": "± 40480.6224842141"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 100)",
            "value": 10335220.040625,
            "unit": "ns",
            "range": "± 89934.9273203857"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 500)",
            "value": 62938172.041666664,
            "unit": "ns",
            "range": "± 934438.986739568"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.SingleStreamUpload",
            "value": 21.097012529770534,
            "unit": "ns",
            "range": "± 0.08785298733343506"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.TwoStreamUpload",
            "value": 37.58642320632934,
            "unit": "ns",
            "range": "± 0.18656712696241437"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.RegisterPlayerFlow",
            "value": 17.47450104728341,
            "unit": "ns",
            "range": "± 0.008475009503675801"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.GetPlayerStateFlow",
            "value": 12.1207238998678,
            "unit": "ns",
            "range": "± 0.008707549284820733"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MovePlayerFlow",
            "value": 23.6420145817101,
            "unit": "ns",
            "range": "± 0.00775838517148718"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.PerformActionFlow",
            "value": 19.22267098352313,
            "unit": "ns",
            "range": "± 0.0124944551731668"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MissingPlayerFailureFlow",
            "value": 10.475670254892773,
            "unit": "ns",
            "range": "± 0.017929904281324866"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.VoidHeartbeatFlow",
            "value": 4.247718637809157,
            "unit": "ns",
            "range": "± 0.0015815091565046261"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.FullGameplaySessionFlow",
            "value": 93.15686382187738,
            "unit": "ns",
            "range": "± 0.035926983370655585"
          }
        ]
      },
      {
        "commit": {
          "author": {
            "name": "Jonas Kamsker",
            "username": "JKamsker",
            "email": "11245306+JKamsker@users.noreply.github.com"
          },
          "committer": {
            "name": "GitHub",
            "username": "web-flow",
            "email": "noreply@github.com"
          },
          "id": "c4d102f9a72be033ebb3f85a25dce565f57187ee",
          "message": "Merge pull request #959 from JKamsker/codex/fix-issue-958\n\nPrevent AD0001 for null array attribute metadata",
          "timestamp": "2026-07-17T11:44:00Z",
          "url": "https://github.com/JKamsker/DotBoxD/commit/c4d102f9a72be033ebb3f85a25dce565f57187ee"
        },
        "date": 1784533703927,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.ParseFrameOnly",
            "value": 13.07751905620098,
            "unit": "ns",
            "range": "± 0.009580712288789539"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.FrameRequest",
            "value": 495.84645144144696,
            "unit": "ns",
            "range": "± 0.711622059368228"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.DeserializeArgument",
            "value": 155.46462784873114,
            "unit": "ns",
            "range": "± 0.27622527370249117"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: False)",
            "value": 11894.797967529297,
            "unit": "ns",
            "range": "± 1184.180434444262"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: True)",
            "value": 8617.740227593316,
            "unit": "ns",
            "range": "± 98.89387477757354"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 10)",
            "value": 1124275.27734375,
            "unit": "ns",
            "range": "± 93041.14593553799"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 100)",
            "value": 10253627.275,
            "unit": "ns",
            "range": "± 431764.7464281387"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 500)",
            "value": 60334588.666666664,
            "unit": "ns",
            "range": "± 932812.8070445808"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.SingleStreamUpload",
            "value": 38.57432350516319,
            "unit": "ns",
            "range": "± 0.28596770837288477"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.TwoStreamUpload",
            "value": 57.22375784516335,
            "unit": "ns",
            "range": "± 0.4496454260349036"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.RegisterPlayerFlow",
            "value": 17.486701801419258,
            "unit": "ns",
            "range": "± 0.02039201029255962"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.GetPlayerStateFlow",
            "value": 12.667349585228497,
            "unit": "ns",
            "range": "± 0.012288188717417403"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MovePlayerFlow",
            "value": 23.610157035291195,
            "unit": "ns",
            "range": "± 0.00915930178445422"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.PerformActionFlow",
            "value": 19.253830870985986,
            "unit": "ns",
            "range": "± 0.008762526809038319"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MissingPlayerFailureFlow",
            "value": 10.501365312933922,
            "unit": "ns",
            "range": "± 0.0568821977774229"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.VoidHeartbeatFlow",
            "value": 4.25253662019968,
            "unit": "ns",
            "range": "± 0.0037433487130063975"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.FullGameplaySessionFlow",
            "value": 93.11030895842447,
            "unit": "ns",
            "range": "± 0.0521953163469118"
          }
        ]
      },
      {
        "commit": {
          "author": {
            "name": "Jonas Kamsker",
            "username": "JKamsker",
            "email": "11245306+JKamsker@users.noreply.github.com"
          },
          "committer": {
            "name": "GitHub",
            "username": "web-flow",
            "email": "noreply@github.com"
          },
          "id": "289211c6bf33b6f13e4b3c66f33990b0e88bf376",
          "message": "Merge pull request #983 from JKamsker/codex/performance-hunt-20260721\n\nAdd lookahead capacity probe and expand performance coverage",
          "timestamp": "2026-07-24T18:14:20Z",
          "url": "https://github.com/JKamsker/DotBoxD/commit/289211c6bf33b6f13e4b3c66f33990b0e88bf376"
        },
        "date": 1785139837508,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.ParseFrameOnly",
            "value": 13.475295141339302,
            "unit": "ns",
            "range": "± 0.00586005552252534"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.FrameRequest",
            "value": 471.3128154542711,
            "unit": "ns",
            "range": "± 0.2132297064468096"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.DeserializeArgument",
            "value": 155.02162721421985,
            "unit": "ns",
            "range": "± 0.5127064166799672"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: False)",
            "value": 10391.628649902344,
            "unit": "ns",
            "range": "± 1504.0262410288913"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: True)",
            "value": 8801.8962890625,
            "unit": "ns",
            "range": "± 1447.8708759415333"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.RpcTelemetryBenchmarks.SuccessfulRequestWithoutListeners",
            "value": 2.8181572556495667,
            "unit": "ns",
            "range": "± 0.008156845862117571"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 10)",
            "value": 1096513.5125,
            "unit": "ns",
            "range": "± 64073.09713626704"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 100)",
            "value": 10205980.869791666,
            "unit": "ns",
            "range": "± 57463.06552736874"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 500)",
            "value": 66763202.76666667,
            "unit": "ns",
            "range": "± 2371968.6025644527"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.SingleStreamUpload",
            "value": 19.35841258466244,
            "unit": "ns",
            "range": "± 0.260230912494755"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.TwoStreamUpload",
            "value": 35.55638902783394,
            "unit": "ns",
            "range": "± 0.5197231320552295"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.RegisterPlayerFlow",
            "value": 17.741311201453208,
            "unit": "ns",
            "range": "± 0.020707124251505657"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.GetPlayerStateFlow",
            "value": 12.755243764983284,
            "unit": "ns",
            "range": "± 0.02121873515261159"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MovePlayerFlow",
            "value": 23.627054664492608,
            "unit": "ns",
            "range": "± 0.013868748697140103"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.PerformActionFlow",
            "value": 19.40081142485142,
            "unit": "ns",
            "range": "± 0.06066441771111808"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MissingPlayerFailureFlow",
            "value": 10.499209970235825,
            "unit": "ns",
            "range": "± 0.01379136232752332"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.VoidHeartbeatFlow",
            "value": 4.250230027569665,
            "unit": "ns",
            "range": "± 0.002033920675437492"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.FullGameplaySessionFlow",
            "value": 94.12462921275034,
            "unit": "ns",
            "range": "± 0.07358560423055702"
          }
        ]
      },
      {
        "commit": {
          "author": {
            "name": "Jonas Kamsker",
            "username": "JKamsker",
            "email": "11245306+JKamsker@users.noreply.github.com"
          },
          "committer": {
            "name": "GitHub",
            "username": "web-flow",
            "email": "noreply@github.com"
          },
          "id": "6f7e8299d53a16479e9cb8cc20b569f127927e12",
          "message": "Merge applicable Dependabot updates (#1001)\n\nAggregate the applicable NuGet, test SDK, and GitHub Actions updates from Dependabot PRs #998, #972, and #875.\\n\\nRoll Meziantou.Analyzer past its false-positive release, retain the compatible Verify.DiffPlex version, regenerate affected gh-aw locks, and align MessagePack consumer pins so the complete CI and package validation matrix remains green.",
          "timestamp": "2026-07-27T12:10:34Z",
          "url": "https://github.com/JKamsker/DotBoxD/commit/6f7e8299d53a16479e9cb8cc20b569f127927e12"
        },
        "date": 1785744394534,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.ParseFrameOnly",
            "value": 13.329155766301685,
            "unit": "ns",
            "range": "± 0.010035599784197234"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.FrameRequest",
            "value": 441.2676263332367,
            "unit": "ns",
            "range": "± 2.549230550046812"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.DeserializeArgument",
            "value": 157.5802195072174,
            "unit": "ns",
            "range": "± 0.1660687357089922"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: False)",
            "value": 10287.326440429688,
            "unit": "ns",
            "range": "± 1562.5242864698391"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: True)",
            "value": 8728.248052978515,
            "unit": "ns",
            "range": "± 1335.7357472026517"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.RpcTelemetryBenchmarks.SuccessfulRequestWithoutListeners",
            "value": 2.8640986047685146,
            "unit": "ns",
            "range": "± 0.05475020942307058"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 10)",
            "value": 1153875.33203125,
            "unit": "ns",
            "range": "± 48013.88962390019"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 100)",
            "value": 10624492.3484375,
            "unit": "ns",
            "range": "± 169835.69046293752"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 500)",
            "value": 67945594.26666667,
            "unit": "ns",
            "range": "± 2345555.2783655557"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.SingleStreamUpload",
            "value": 21.45874169766903,
            "unit": "ns",
            "range": "± 0.08642198274841788"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.TwoStreamUpload",
            "value": 37.44768342971802,
            "unit": "ns",
            "range": "± 0.4025109001665612"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.RegisterPlayerFlow",
            "value": 17.71790865659714,
            "unit": "ns",
            "range": "± 0.018748620395579035"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.GetPlayerStateFlow",
            "value": 12.192787610822254,
            "unit": "ns",
            "range": "± 0.010441554268135976"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MovePlayerFlow",
            "value": 23.629567470815445,
            "unit": "ns",
            "range": "± 0.014606894532885367"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.PerformActionFlow",
            "value": 19.23558090031147,
            "unit": "ns",
            "range": "± 0.011711223014842677"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MissingPlayerFailureFlow",
            "value": 10.453668304615551,
            "unit": "ns",
            "range": "± 0.0031942578969640684"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.VoidHeartbeatFlow",
            "value": 4.279315458403693,
            "unit": "ns",
            "range": "± 0.04933169476450882"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.FullGameplaySessionFlow",
            "value": 93.84719675117069,
            "unit": "ns",
            "range": "± 0.14890945461209612"
          }
        ]
      },
      {
        "commit": {
          "author": {
            "name": "Jonas Kamsker",
            "username": "JKamsker",
            "email": "11245306+JKamsker@users.noreply.github.com"
          },
          "committer": {
            "name": "Jonas Kamsker",
            "username": "JKamsker",
            "email": "11245306+JKamsker@users.noreply.github.com"
          },
          "id": "36e4ee5c405258f8d796c94f0aa629729fe71ee3",
          "message": "Upgrade lighter agentic workflows to GPT-5.6 Terra\n\nRun the smoke test, discovery dispatcher, red-test worker, and fix worker with gpt-5.6-terra at xhigh reasoning instead of gpt-5.5 at high reasoning.\n\nRegenerate their gh-aw lock files so both the agent and threat-detection phases use the requested model configuration.",
          "timestamp": "2026-08-09T19:07:37Z",
          "url": "https://github.com/JKamsker/DotBoxD/commit/36e4ee5c405258f8d796c94f0aa629729fe71ee3"
        },
        "date": 1786341747307,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.ParseFrameOnly",
            "value": 17.79829130238957,
            "unit": "ns",
            "range": "± 0.00933599192182659"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.FrameRequest",
            "value": 441.50329542160034,
            "unit": "ns",
            "range": "± 0.21263676850994281"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.DeserializeArgument",
            "value": 165.80821353197098,
            "unit": "ns",
            "range": "± 0.031924639663965984"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: False)",
            "value": 8894.185083007813,
            "unit": "ns",
            "range": "± 1276.637443299412"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: True)",
            "value": 6915.939056396484,
            "unit": "ns",
            "range": "± 241.92558053863738"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.RpcTelemetryBenchmarks.SuccessfulRequestWithoutListeners",
            "value": 2.598578305542469,
            "unit": "ns",
            "range": "± 0.04748056192873063"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 10)",
            "value": 929877.9828125,
            "unit": "ns",
            "range": "± 4678.532354006444"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 100)",
            "value": 9484459.09375,
            "unit": "ns",
            "range": "± 348040.31067669933"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 500)",
            "value": 62579985.037037045,
            "unit": "ns",
            "range": "± 1369298.6536376171"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.SingleStreamUpload",
            "value": 18.504666576782864,
            "unit": "ns",
            "range": "± 0.02046277375918209"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.TwoStreamUpload",
            "value": 41.628823240598045,
            "unit": "ns",
            "range": "± 0.05268366641071443"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.RegisterPlayerFlow",
            "value": 19.397318813204766,
            "unit": "ns",
            "range": "± 0.02443962326102173"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.GetPlayerStateFlow",
            "value": 13.325577944517136,
            "unit": "ns",
            "range": "± 0.015891779328048947"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MovePlayerFlow",
            "value": 27.009593963623047,
            "unit": "ns",
            "range": "± 0.02043680299738075"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.PerformActionFlow",
            "value": 20.323244631290436,
            "unit": "ns",
            "range": "± 0.003244458394587628"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MissingPlayerFailureFlow",
            "value": 11.84417108198007,
            "unit": "ns",
            "range": "± 0.00618130582653022"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.VoidHeartbeatFlow",
            "value": 5.438774055242538,
            "unit": "ns",
            "range": "± 0.00866164668003911"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.FullGameplaySessionFlow",
            "value": 104.89155173301697,
            "unit": "ns",
            "range": "± 0.0319637570044911"
          }
        ]
      },
      {
        "commit": {
          "author": {
            "name": "Jonas Kamsker",
            "username": "JKamsker",
            "email": "11245306+JKamsker@users.noreply.github.com"
          },
          "committer": {
            "name": "GitHub",
            "username": "web-flow",
            "email": "noreply@github.com"
          },
          "id": "b7a733ff8aca5982e8711ad8cc2e3e7dbd608104",
          "message": "Merge pull request #1104 from JKamsker/codex/merge-sweep-fixed-20260815\n\nIntegrate sweep-fixed surprise fixes (2026-08-15)",
          "timestamp": "2026-08-15T12:22:54Z",
          "url": "https://github.com/JKamsker/DotBoxD/commit/b7a733ff8aca5982e8711ad8cc2e3e7dbd608104"
        },
        "date": 1786943800092,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.ParseFrameOnly",
            "value": 17.89395440220833,
            "unit": "ns",
            "range": "± 0.009365454319065162"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.FrameRequest",
            "value": 434.3457273840904,
            "unit": "ns",
            "range": "± 0.18495786296658956"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.DeserializeArgument",
            "value": 166.43060821294785,
            "unit": "ns",
            "range": "± 0.08338693615031591"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: False)",
            "value": 8219.235337999133,
            "unit": "ns",
            "range": "± 211.13733615630053"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: True)",
            "value": 7173.797416687012,
            "unit": "ns",
            "range": "± 143.51108274546465"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.RpcTelemetryBenchmarks.SuccessfulRequestWithoutListeners",
            "value": 2.5266855858266353,
            "unit": "ns",
            "range": "± 0.0027036723974499547"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 10)",
            "value": 1234859.5859375,
            "unit": "ns",
            "range": "± 87631.62149643805"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 100)",
            "value": 28996994.833333332,
            "unit": "ns",
            "range": "± 360890.5735876541"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 500)",
            "value": 484954102.9,
            "unit": "ns",
            "range": "± 1935202.5488253995"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.SingleStreamUpload",
            "value": 18.7118465701739,
            "unit": "ns",
            "range": "± 0.027434065441885154"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.TwoStreamUpload",
            "value": 34.27293512225151,
            "unit": "ns",
            "range": "± 0.17905037283516861"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.RegisterPlayerFlow",
            "value": 19.457852602005005,
            "unit": "ns",
            "range": "± 0.04293322543328686"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.GetPlayerStateFlow",
            "value": 13.318913532627953,
            "unit": "ns",
            "range": "± 0.01718925956994828"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MovePlayerFlow",
            "value": 27.024165573716164,
            "unit": "ns",
            "range": "± 0.017936490026788512"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.PerformActionFlow",
            "value": 20.325154427438974,
            "unit": "ns",
            "range": "± 0.006290316517268049"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MissingPlayerFailureFlow",
            "value": 11.84596609738138,
            "unit": "ns",
            "range": "± 0.007711869360124374"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.VoidHeartbeatFlow",
            "value": 5.448527459055185,
            "unit": "ns",
            "range": "± 0.01103549465248231"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.FullGameplaySessionFlow",
            "value": 104.27813039223354,
            "unit": "ns",
            "range": "± 0.048785126851310694"
          }
        ]
      },
      {
        "commit": {
          "author": {
            "name": "Jonas Kamsker",
            "username": "JKamsker",
            "email": "11245306+JKamsker@users.noreply.github.com"
          },
          "committer": {
            "name": "GitHub",
            "username": "web-flow",
            "email": "noreply@github.com"
          },
          "id": "1e689eb9e1080175bbf552b765a3736d7c6aef7e",
          "message": "Merge pull request #1208 from JKamsker/codex/sweep-fixed-20260823\n\nIntegrate fixed surprise sweep",
          "timestamp": "2026-08-23T14:50:47Z",
          "url": "https://github.com/JKamsker/DotBoxD/commit/1e689eb9e1080175bbf552b765a3736d7c6aef7e"
        },
        "date": 1787548853404,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.ParseFrameOnly",
            "value": 13.344282180070877,
            "unit": "ns",
            "range": "± 0.011021642285819387"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.FrameRequest",
            "value": 434.9297725359599,
            "unit": "ns",
            "range": "± 0.4937843164362853"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.DeserializeArgument",
            "value": 155.1277367538876,
            "unit": "ns",
            "range": "± 0.2506695784701038"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: False)",
            "value": 9891.086279296875,
            "unit": "ns",
            "range": "± 550.0084341386889"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: True)",
            "value": 9427.175823974609,
            "unit": "ns",
            "range": "± 1345.7718302676753"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.RpcTelemetryBenchmarks.SuccessfulRequestWithoutListeners",
            "value": 2.813513368368149,
            "unit": "ns",
            "range": "± 0.0021270267339120416"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 10)",
            "value": 1414469.06875,
            "unit": "ns",
            "range": "± 14280.824296960278"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 100)",
            "value": 30545537.959375,
            "unit": "ns",
            "range": "± 221690.13392301046"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 500)",
            "value": 521052445.4,
            "unit": "ns",
            "range": "± 2017488.5005561411"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.SingleStreamUpload",
            "value": 21.896299669146536,
            "unit": "ns",
            "range": "± 0.048968843935464815"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.TwoStreamUpload",
            "value": 23.238711974024774,
            "unit": "ns",
            "range": "± 0.046662878705549804"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.RegisterPlayerFlow",
            "value": 17.728730854060913,
            "unit": "ns",
            "range": "± 0.017555168854457067"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.GetPlayerStateFlow",
            "value": 12.183753389120103,
            "unit": "ns",
            "range": "± 0.015178121012313604"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MovePlayerFlow",
            "value": 23.629125651386047,
            "unit": "ns",
            "range": "± 0.016243991671176863"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.PerformActionFlow",
            "value": 19.226755622360443,
            "unit": "ns",
            "range": "± 0.004992253212475921"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MissingPlayerFailureFlow",
            "value": 10.48810855448246,
            "unit": "ns",
            "range": "± 0.013218826695704832"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.VoidHeartbeatFlow",
            "value": 4.248872108757496,
            "unit": "ns",
            "range": "± 0.0029928537208586447"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.FullGameplaySessionFlow",
            "value": 93.53162174754672,
            "unit": "ns",
            "range": "± 0.029970101773582652"
          }
        ]
      },
      {
        "commit": {
          "author": {
            "name": "Jonas Kamsker",
            "username": "JKamsker",
            "email": "11245306+JKamsker@users.noreply.github.com"
          },
          "committer": {
            "name": "Jonas Kamsker",
            "username": "JKamsker",
            "email": "11245306+JKamsker@users.noreply.github.com"
          },
          "id": "72a007a658bd567c5bf79d51865bb122f1aac79f",
          "message": "Prevent duplicate explore comment declarations",
          "timestamp": "2026-08-26T09:42:23Z",
          "url": "https://github.com/JKamsker/DotBoxD/commit/72a007a658bd567c5bf79d51865bb122f1aac79f"
        },
        "date": 1788174578262,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.ParseFrameOnly",
            "value": 9.12303828895092,
            "unit": "ns",
            "range": "± 0.1514995856133352"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.FrameRequest",
            "value": 252.55282611846923,
            "unit": "ns",
            "range": "± 0.5940082892213833"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.DeserializeArgument",
            "value": 97.08947196602821,
            "unit": "ns",
            "range": "± 0.5857903494264526"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: False)",
            "value": 7537.414459228516,
            "unit": "ns",
            "range": "± 475.84026519568124"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: True)",
            "value": 5652.596527099609,
            "unit": "ns",
            "range": "± 74.8077299085344"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.RpcTelemetryBenchmarks.SuccessfulRequestWithoutListeners",
            "value": 2.169794014841318,
            "unit": "ns",
            "range": "± 0.10224683378788334"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 10)",
            "value": 909447.7568359375,
            "unit": "ns",
            "range": "± 7764.695443791022"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 100)",
            "value": 17393353.166666668,
            "unit": "ns",
            "range": "± 176318.64112643024"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 500)",
            "value": 290920018.2222222,
            "unit": "ns",
            "range": "± 2662765.379392718"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.SingleStreamUpload",
            "value": 17.335363182756637,
            "unit": "ns",
            "range": "± 0.0816075123611881"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.TwoStreamUpload",
            "value": 18.26742976076073,
            "unit": "ns",
            "range": "± 0.08787087754205361"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.RegisterPlayerFlow",
            "value": 11.178870368334982,
            "unit": "ns",
            "range": "± 0.13552110381519092"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.GetPlayerStateFlow",
            "value": 7.733830355107784,
            "unit": "ns",
            "range": "± 0.024706732631533616"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MovePlayerFlow",
            "value": 15.464462938904763,
            "unit": "ns",
            "range": "± 0.414680057062319"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.PerformActionFlow",
            "value": 13.228187575936317,
            "unit": "ns",
            "range": "± 0.008984820771262194"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MissingPlayerFailureFlow",
            "value": 6.7677953671664,
            "unit": "ns",
            "range": "± 0.01989343488825958"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.VoidHeartbeatFlow",
            "value": 2.0537198566728168,
            "unit": "ns",
            "range": "± 0.003054244338784015"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.FullGameplaySessionFlow",
            "value": 61.669825837016106,
            "unit": "ns",
            "range": "± 0.26255272451286277"
          }
        ]
      },
      {
        "commit": {
          "author": {
            "name": "Jonas Kamsker",
            "username": "JKamsker",
            "email": "11245306+JKamsker@users.noreply.github.com"
          },
          "committer": {
            "name": "GitHub",
            "username": "web-flow",
            "email": "noreply@github.com"
          },
          "id": "b35bd950bb5e8cd09a7ebd2ceffdce1487bd52ce",
          "message": "Merge pull request #1298 from JKamsker/codex/merge-sweep-fixed-20260906\n\nIntegrate surprise-hunt fixes (September 6 sweep)",
          "timestamp": "2026-09-06T11:58:20Z",
          "url": "https://github.com/JKamsker/DotBoxD/commit/b35bd950bb5e8cd09a7ebd2ceffdce1487bd52ce"
        },
        "date": 1788774023385,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.ParseFrameOnly",
            "value": 17.83367455336783,
            "unit": "ns",
            "range": "± 0.01982589248425384"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.FrameRequest",
            "value": 440.59346750047473,
            "unit": "ns",
            "range": "± 0.2816830377545489"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.DeserializeArgument",
            "value": 163.66560843255786,
            "unit": "ns",
            "range": "± 0.125389300777766"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: False)",
            "value": 9210.999731445312,
            "unit": "ns",
            "range": "± 1565.4096348690623"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: True)",
            "value": 7146.149258422852,
            "unit": "ns",
            "range": "± 545.477536766955"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.RpcTelemetryBenchmarks.SuccessfulRequestWithoutListeners",
            "value": 2.5651125792000027,
            "unit": "ns",
            "range": "± 0.005065536075534017"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 10)",
            "value": 1383962.1046006945,
            "unit": "ns",
            "range": "± 6188.645287913184"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 100)",
            "value": 45971740.79090909,
            "unit": "ns",
            "range": "± 121486.0037988263"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 500)",
            "value": 904116851.3,
            "unit": "ns",
            "range": "± 7720083.935236068"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.SingleStreamUpload",
            "value": 19.03191961844762,
            "unit": "ns",
            "range": "± 0.03279910567351605"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.TwoStreamUpload",
            "value": 21.923770236968995,
            "unit": "ns",
            "range": "± 0.04335628741056701"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.RegisterPlayerFlow",
            "value": 19.462994155287742,
            "unit": "ns",
            "range": "± 0.08931323187586802"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.GetPlayerStateFlow",
            "value": 13.302589866850111,
            "unit": "ns",
            "range": "± 0.015877608645651277"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MovePlayerFlow",
            "value": 26.9883620262146,
            "unit": "ns",
            "range": "± 0.0061249252662108344"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.PerformActionFlow",
            "value": 20.323894841803444,
            "unit": "ns",
            "range": "± 0.003722692526755901"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MissingPlayerFailureFlow",
            "value": 11.8293038867414,
            "unit": "ns",
            "range": "± 0.0017944232606334585"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.VoidHeartbeatFlow",
            "value": 5.427240685559809,
            "unit": "ns",
            "range": "± 0.005055814212632166"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.FullGameplaySessionFlow",
            "value": 104.06426194310188,
            "unit": "ns",
            "range": "± 0.0356007417379987"
          }
        ]
      },
      {
        "commit": {
          "author": {
            "name": "Jonas Kamsker",
            "username": "JKamsker",
            "email": "11245306+JKamsker@users.noreply.github.com"
          },
          "committer": {
            "name": "GitHub",
            "username": "web-flow",
            "email": "noreply@github.com"
          },
          "id": "7220124b3537450897669d684b00ee81181308d3",
          "message": "Merge pull request #1320 from JKamsker/codex/merge-sweep-fixed-20260911\n\nIntegrate September 11 surprise sweep fixes",
          "timestamp": "2026-09-11T21:12:42Z",
          "url": "https://github.com/JKamsker/DotBoxD/commit/7220124b3537450897669d684b00ee81181308d3"
        },
        "date": 1789380712656,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.ParseFrameOnly",
            "value": 11.704580007120967,
            "unit": "ns",
            "range": "± 0.02066783497592712"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.FrameRequest",
            "value": 343.01007809638975,
            "unit": "ns",
            "range": "± 1.0053506482378565"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.DeserializeArgument",
            "value": 135.0345937013626,
            "unit": "ns",
            "range": "± 0.3904221760890292"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: False)",
            "value": 10539.510876464843,
            "unit": "ns",
            "range": "± 393.713208460796"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: True)",
            "value": 8820.332000732422,
            "unit": "ns",
            "range": "± 354.40734587678344"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.RpcTelemetryBenchmarks.SuccessfulRequestWithoutListeners",
            "value": 2.0057014815509318,
            "unit": "ns",
            "range": "± 0.03155630958790531"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 10)",
            "value": 1485197.970920139,
            "unit": "ns",
            "range": "± 25866.30377988609"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 100)",
            "value": 38526308.4,
            "unit": "ns",
            "range": "± 124006.67078495795"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 500)",
            "value": 806362479.8888888,
            "unit": "ns",
            "range": "± 3149721.2032258287"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.SingleStreamUpload",
            "value": 25.482665181159973,
            "unit": "ns",
            "range": "± 0.08526817460038022"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.TwoStreamUpload",
            "value": 25.789890483021736,
            "unit": "ns",
            "range": "± 0.08936324823078053"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.RegisterPlayerFlow",
            "value": 14.22566725479232,
            "unit": "ns",
            "range": "± 0.03327004982902473"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.GetPlayerStateFlow",
            "value": 9.95224499536885,
            "unit": "ns",
            "range": "± 0.01637269967500552"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MovePlayerFlow",
            "value": 19.82227393388748,
            "unit": "ns",
            "range": "± 0.13006790276659647"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.PerformActionFlow",
            "value": 17.13845647573471,
            "unit": "ns",
            "range": "± 0.06043519824343965"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MissingPlayerFailureFlow",
            "value": 8.351045116782188,
            "unit": "ns",
            "range": "± 0.037917886216270034"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.VoidHeartbeatFlow",
            "value": 1.9402673467993736,
            "unit": "ns",
            "range": "± 0.0119700499572273"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.FullGameplaySessionFlow",
            "value": 82.48260751962661,
            "unit": "ns",
            "range": "± 0.15600376973680827"
          }
        ]
      },
      {
        "commit": {
          "author": {
            "name": "Jonas Kamsker",
            "username": "JKamsker",
            "email": "11245306+JKamsker@users.noreply.github.com"
          },
          "committer": {
            "name": "GitHub",
            "username": "web-flow",
            "email": "noreply@github.com"
          },
          "id": "2f568e9b76be2b1a0ff4c26ae9d2fcac0f3e8203",
          "message": "Merge pull request #1345 from JKamsker/codex/merge-sweep-fixed-20260915\n\nIntegrate surprise-hunt fixes (2026-09-15)",
          "timestamp": "2026-09-15T07:28:15Z",
          "url": "https://github.com/JKamsker/DotBoxD/commit/2f568e9b76be2b1a0ff4c26ae9d2fcac0f3e8203"
        },
        "date": 1789985777196,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.ParseFrameOnly",
            "value": 17.846079389254253,
            "unit": "ns",
            "range": "± 0.0207846755222759"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.FrameRequest",
            "value": 432.95627827114527,
            "unit": "ns",
            "range": "± 1.341460927065448"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.DeserializeArgument",
            "value": 164.58597642183304,
            "unit": "ns",
            "range": "± 0.11263286651557114"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: False)",
            "value": 8205.145534939236,
            "unit": "ns",
            "range": "± 125.41581780757961"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: True)",
            "value": 6766.987731933594,
            "unit": "ns",
            "range": "± 77.36719765567948"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.RpcTelemetryBenchmarks.SuccessfulRequestWithoutListeners",
            "value": 2.5637811049818993,
            "unit": "ns",
            "range": "± 0.002518695209864728"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 10)",
            "value": 1403405.5400390625,
            "unit": "ns",
            "range": "± 15546.056522293029"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 100)",
            "value": 44591721.89999999,
            "unit": "ns",
            "range": "± 240383.25357904454"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 500)",
            "value": 895458647.9,
            "unit": "ns",
            "range": "± 8245988.91653581"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.SingleStreamUpload",
            "value": 19.28712327943908,
            "unit": "ns",
            "range": "± 0.12438080710372644"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.TwoStreamUpload",
            "value": 22.197532441467047,
            "unit": "ns",
            "range": "± 0.051140712724440304"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.RegisterPlayerFlow",
            "value": 19.438132002949715,
            "unit": "ns",
            "range": "± 0.048515131037342715"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.GetPlayerStateFlow",
            "value": 13.409472435712814,
            "unit": "ns",
            "range": "± 0.015273220837390649"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MovePlayerFlow",
            "value": 27.048823177814484,
            "unit": "ns",
            "range": "± 0.011590724621637643"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.PerformActionFlow",
            "value": 20.3170955888927,
            "unit": "ns",
            "range": "± 0.002167962740422433"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MissingPlayerFailureFlow",
            "value": 11.84898991882801,
            "unit": "ns",
            "range": "± 0.021478586403063306"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.VoidHeartbeatFlow",
            "value": 5.433756424321069,
            "unit": "ns",
            "range": "± 0.0060991458947967404"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.FullGameplaySessionFlow",
            "value": 105.18732723924849,
            "unit": "ns",
            "range": "± 0.028291032126394094"
          }
        ]
      },
      {
        "commit": {
          "author": {
            "name": "Jonas Kamsker",
            "username": "JKamsker",
            "email": "11245306+JKamsker@users.noreply.github.com"
          },
          "committer": {
            "name": "GitHub",
            "username": "web-flow",
            "email": "noreply@github.com"
          },
          "id": "c305ecbf51992cda417b27866edbc262520fd8a0",
          "message": "Fix query correctness, allocations, validation, and resource cleanup (#1392)\n\n* Avoid registry snapshots when returning instance leases\n\n* Validate RPC stream handle envelope fields consistently\n\n* Dispose pinned HTTP transport when response cleanup fails\n\n* Remove per-comparison closures from numeric query evaluation\n\n* Validate readable query properties before reflection access\n\n* Preserve mixed numeric equality in event query routing\n\n* Preserve numeric bounds when compiling event index checks\n\n* Avoid enumerator allocations in event index matching\n\n* Isolate stream cancellation callback failures during cleanup\n\n* Preserve borrowed pipe data when a pending read is canceled\n\n* Create new Unix compiled cache roots with owner-only permissions\n\n* Defer unused host dictionaries to reduce cold-host allocations\n\n* Avoid prefix string allocations in wildcard capability matching\n\n* Avoid collection snapshots and boxing in capability checks\n\n* Reject frame size settings above the protocol maximum\n\n* Reject unsupported string comparers during query translation\n\n* Capture query collection operands once during translation\n\n* Evaluate constant conversions when translating queries\n\n* Serialize named pipe server lifecycle transitions\n\n* Validate immutable set comparers during query translation\n\n* Remove per-node scratch allocations from query validation\n\n* Validate query field paths without substring allocations\n\n* Remove boxed enumerators from interpreted query evaluation\n\n* Await queued subscription delivery in concurrency regression\n\n* Validate sorted list key-view comparers during translation\n\n* Allow asynchronous cleanup to unwind in receive retention regression\n\n* Validate comparers through nested dictionary key views\n\n* Evaluate collection conversions before translating membership\n\n* Check interleaved lifecycle assertions before expected task failure\n\n* Preserve converted span contents during query translation\n\n* Preserve boolean conversion semantics in query predicates\n\n* Validate membership comparers through framework collection wrappers\n\n* Avoid conversion exceptions for nonnumeric query values\n\n* Serialize TCP server listener startup and shutdown\n\n* Keep TCP accept cancellation scoped to its listener\n\n* Avoid numeric conversion exceptions for incompatible framework values\n\n* Preserve unobserved live update failures across flushes\n\n* Isolate numeric allocation measurements from harness optimization\n\n* Preserve exact decimal and unsigned live-setting bounds\n\n* Support inherited live-context interface properties\n\n* Release collectible live-setting types from the property cache\n\n* Release collectible host-service return types from the reader cache\n\n* Log GameServer extension failures on the server\n\n* Preserve interruption errors after successful binding audits\n\n* Release collectible event types from the capability metadata cache\n\n* Avoid task wrappers for completed void server extension calls\n\n* Reuse stateless ValueTask completions in server extension proxies\n\n* Keep caller cancellation out of GameServer failure diagnostics\n\n* Preserve GameServer failures when diagnostic output throws\n\n* Release collectible types from RPC marshalling caches\n\n* Release collectible capability parameter types from the accessor cache\n\n* Release compiled expected cache keys with their execution plans\n\n* Avoid boxing decimal capability parameters during formatting\n\n* Avoid boxing formattable capability parameter values\n\n* Resolve inherited interface properties in event query paths\n\n* Release collectible event types from shared query readers\n\n* Preserve declared event types when evaluating queries\n\n* Resolve the nearest class member in query paths\n\n* Release oversized event routing buffers after publish\n\n* Wait for asynchronous cleanup in TCP retention regression\n\n* Avoid temporary query values when routing strings\n\n* Validate actual collection Contains dispatch before translation\n\n* Preserve LINQ Contains dispatch when capturing queries\n\n* Read collection comparers from framework declarations\n\n* Capture inherited collection membership through framework enumerators\n\n* Preserve declared element types when capturing membership values\n\n* Preserve empty-span semantics when captured arrays are null\n\n* Stabilize literal allocation measurements after type unloading\n\n* Validate actual scalar comparison methods before translation\n\n* Reject custom boolean negation methods before operand capture\n\n* Reject reference identity comparisons against captured values\n\n* Treat runtime NaN values as unordered in query comparisons\n\n* Reuse immutable boolean query values to reduce routing allocations\n\n* Validate conversion methods before lowering event member paths\n\n* Set an explicit wall-time budget for the GameServer demo\n\n* Release completed query callbacks when disposed handles are retained\n\n* Release idle query dispatchers without weakening active subscriptions\n\n* Preserve exact enum conversions in authored queries\n\n* Support default span comparers in portable collection membership\n\n* Release collectible payload types from constructor validation caches\n\n* Release unused assemblies from generated service lookup caches\n\n* Observe handled instance disposal completion failures\n\n* Release instance references from disposed registry leases\n\n* Complete instance releases after registry cleanup\n\n* Release receiver references from disposed remote streams\n\n* Release completed remote enumeration ownership\n\n* Release completed streaming context ownership\n\n* Provide handwritten dispatchers through concrete generic calls\n\n* Release owned stream attachment sources after cleanup\n\n* Preserve unsent borrowed pipe data after send failures\n\n* Bound pipe upload chunks to the stream frame size\n\n* Keep outbound cleanup tied to its original registration\n\n* Retain attachment registration until canceled pumps finish\n\n* Preserve active attachment sources when another call fails setup\n\n* Skip negative stream IDs promptly after counter overflow\n\n* Avoid task wrappers for completed DNS results\n\n* Give worker audit fixtures time to validate covered runs\n\n* Isolate the source line guard regression fixture\n\n* Avoid allocating resolved HTTP request settings\n\n* Observe shared compilation failures after waiter cancellation\n\n* Keep cached plan metadata validation consistent\n\n* Release unused prepared plan identities from host caches\n\n* Bound prepared worker plans and release disposed cache entries\n\n* Measure steady-state field path validation allocations\n\n* Release worker host ownership when clients are disposed\n\n* Release compiler and artifact ownership when hosts are disposed\n\n* Use fixed-time comparison for execution plan seals\n\n* Avoid temporary lists during async pump cleanup\n\n* Avoid allocating async pump restoration scopes\n\n* Preserve the existing async pump factory binary contract\n\n* Release audit observers when sandbox hosts are disposed\n\n* Avoid iterator allocations when publishing audit events\n\n* Release stream chunk owners after disposal\n\n* Snapshot external audit events before validation\n\n* Snapshot audit fields before validating their values\n\n* Release configured worker clients when hosts are disposed\n\n* Observe worker failures after canceled or expired waits\n\n* Observe late DNS failures after HTTP cancellation\n\n* Snapshot DNS addresses before validation and pinning\n\n* Avoid capturing caller context in fault observers\n\n* Stabilize repeated pump disposal allocation measurements\n\n* Observe abandoned RPC response failures",
          "timestamp": "2026-09-27T14:16:50Z",
          "url": "https://github.com/JKamsker/DotBoxD/commit/c305ecbf51992cda417b27866edbc262520fd8a0"
        },
        "date": 1790594117386,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.ParseFrameOnly",
            "value": 13.922743386030197,
            "unit": "ns",
            "range": "± 0.023713654294633235"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.FrameRequest",
            "value": 454.74840054512026,
            "unit": "ns",
            "range": "± 0.36247701156167644"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.DeserializeArgument",
            "value": 152.46238244904413,
            "unit": "ns",
            "range": "± 0.36431191606083524"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: False)",
            "value": 10317.03416748047,
            "unit": "ns",
            "range": "± 1449.1995601118022"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: True)",
            "value": 8706.966723632813,
            "unit": "ns",
            "range": "± 1360.710534834867"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.RpcTelemetryBenchmarks.SuccessfulRequestWithoutListeners",
            "value": 2.8970874305814505,
            "unit": "ns",
            "range": "± 0.0023180180760063785"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 10)",
            "value": 1775007.734375,
            "unit": "ns",
            "range": "± 75282.31014614867"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 100)",
            "value": 50126282.355555564,
            "unit": "ns",
            "range": "± 179335.9682559183"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 500)",
            "value": 1006405371.1,
            "unit": "ns",
            "range": "± 2358383.985689893"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.SingleStreamUpload",
            "value": 20.92633118894365,
            "unit": "ns",
            "range": "± 0.06863370221022408"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.TwoStreamUpload",
            "value": 22.7848485675123,
            "unit": "ns",
            "range": "± 0.11542624677901081"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.RegisterPlayerFlow",
            "value": 17.725786838680506,
            "unit": "ns",
            "range": "± 0.02631326297813459"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.GetPlayerStateFlow",
            "value": 12.851002180576325,
            "unit": "ns",
            "range": "± 0.10374549486911198"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MovePlayerFlow",
            "value": 23.62422971924146,
            "unit": "ns",
            "range": "± 0.022483343251329457"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.PerformActionFlow",
            "value": 19.220389646291732,
            "unit": "ns",
            "range": "± 0.011667703062169693"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MissingPlayerFailureFlow",
            "value": 10.461045061548552,
            "unit": "ns",
            "range": "± 0.003059089146081214"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.VoidHeartbeatFlow",
            "value": 4.259988921384017,
            "unit": "ns",
            "range": "± 0.018570781160342456"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.FullGameplaySessionFlow",
            "value": 92.60342898633745,
            "unit": "ns",
            "range": "± 0.03756446627946028"
          }
        ]
      },
      {
        "commit": {
          "author": {
            "name": "Jonas Kamsker",
            "username": "JKamsker",
            "email": "11245306+JKamsker@users.noreply.github.com"
          },
          "committer": {
            "name": "GitHub",
            "username": "web-flow",
            "email": "noreply@github.com"
          },
          "id": "56c8a1fd50e589b525bca7609f3c5b02ba5af6f2",
          "message": "Preserve RPC member metadata and release connection host captures (#1437)",
          "timestamp": "2026-10-03T19:03:17Z",
          "url": "https://github.com/JKamsker/DotBoxD/commit/56c8a1fd50e589b525bca7609f3c5b02ba5af6f2"
        },
        "date": 1791200995689,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.ParseFrameOnly",
            "value": 13.35049756616354,
            "unit": "ns",
            "range": "± 0.007778656437917661"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.FrameRequest",
            "value": 451.1528885099623,
            "unit": "ns",
            "range": "± 0.1695019859893555"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.DeserializeArgument",
            "value": 154.86615734100343,
            "unit": "ns",
            "range": "± 0.2984483842399005"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: False)",
            "value": 11190.584594726562,
            "unit": "ns",
            "range": "± 1691.6139902056561"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: True)",
            "value": 8954.817498779297,
            "unit": "ns",
            "range": "± 1523.3405915354058"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.RpcTelemetryBenchmarks.SuccessfulRequestWithoutListeners",
            "value": 2.8071667037904264,
            "unit": "ns",
            "range": "± 0.0038458940391560264"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 10)",
            "value": 1742966.596875,
            "unit": "ns",
            "range": "± 79846.4543226676"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 100)",
            "value": 49287992.89999999,
            "unit": "ns",
            "range": "± 245333.08047681797"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 500)",
            "value": 950023815.4,
            "unit": "ns",
            "range": "± 5836467.900071263"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.SingleStreamUpload",
            "value": 21.04453448653221,
            "unit": "ns",
            "range": "± 0.1252080258031374"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.TwoStreamUpload",
            "value": 22.379713183641435,
            "unit": "ns",
            "range": "± 0.13768940208301478"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.RegisterPlayerFlow",
            "value": 17.732296506563824,
            "unit": "ns",
            "range": "± 0.025871147726338587"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.GetPlayerStateFlow",
            "value": 12.328865638375282,
            "unit": "ns",
            "range": "± 0.12096089419149061"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MovePlayerFlow",
            "value": 23.651936375432545,
            "unit": "ns",
            "range": "± 0.008350732703327979"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.PerformActionFlow",
            "value": 19.22412229478359,
            "unit": "ns",
            "range": "± 0.010637280499044326"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MissingPlayerFailureFlow",
            "value": 10.462272523177994,
            "unit": "ns",
            "range": "± 0.009233024267696129"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.VoidHeartbeatFlow",
            "value": 4.249491337272856,
            "unit": "ns",
            "range": "± 0.001956895648612197"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.FullGameplaySessionFlow",
            "value": 93.00545385811064,
            "unit": "ns",
            "range": "± 0.07196500378040796"
          }
        ]
      },
      {
        "commit": {
          "author": {
            "name": "Jonas Kamsker",
            "username": "JKamsker",
            "email": "11245306+JKamsker@users.noreply.github.com"
          },
          "committer": {
            "name": "GitHub",
            "username": "web-flow",
            "email": "noreply@github.com"
          },
          "id": "ec8edae10d50bb55af60508c812739371f94983a",
          "message": "Merge pull request #1563 from JKamsker/fix/mutation-kernels-json\n\nKill surviving kernels-json mutants (mutation score 94.66% -> 100%)",
          "timestamp": "2026-11-19T12:25:44Z",
          "url": "https://github.com/JKamsker/DotBoxD/commit/ec8edae10d50bb55af60508c812739371f94983a"
        },
        "date": 1795446462839,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.ParseFrameOnly",
            "value": 9.370186385181215,
            "unit": "ns",
            "range": "± 0.01450091423500053"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.FrameRequest",
            "value": 250.02187609672546,
            "unit": "ns",
            "range": "± 11.719040569291792"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.DeserializeArgument",
            "value": 105.23228120803833,
            "unit": "ns",
            "range": "± 1.4343870513330463"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: False)",
            "value": 7394.8969055175785,
            "unit": "ns",
            "range": "± 364.09723759346383"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: True)",
            "value": 5633.756536865234,
            "unit": "ns",
            "range": "± 71.78562333529824"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.RpcTelemetryBenchmarks.SuccessfulRequestWithoutListeners",
            "value": 1.8220502361655235,
            "unit": "ns",
            "range": "± 0.0012154558986023816"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 10)",
            "value": 945546.666796875,
            "unit": "ns",
            "range": "± 32852.97335202597"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 100)",
            "value": 7759238.163194444,
            "unit": "ns",
            "range": "± 237978.52133383535"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 500)",
            "value": 62900925.125,
            "unit": "ns",
            "range": "± 2720249.4706831635"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.SingleStreamUpload",
            "value": 19.71771812438965,
            "unit": "ns",
            "range": "± 0.13259310417689907"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.TwoStreamUpload",
            "value": 21.93108375966549,
            "unit": "ns",
            "range": "± 1.1935162197882958"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.RegisterPlayerFlow",
            "value": 10.985690081492066,
            "unit": "ns",
            "range": "± 0.018731041452374707"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.GetPlayerStateFlow",
            "value": 7.869694709777832,
            "unit": "ns",
            "range": "± 0.2682575792701529"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MovePlayerFlow",
            "value": 15.68247472246488,
            "unit": "ns",
            "range": "± 0.6527705122455322"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.PerformActionFlow",
            "value": 13.069483537226915,
            "unit": "ns",
            "range": "± 0.07702344497775175"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MissingPlayerFailureFlow",
            "value": 6.794606829062104,
            "unit": "ns",
            "range": "± 0.04277701031809038"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.VoidHeartbeatFlow",
            "value": 2.0345765347592533,
            "unit": "ns",
            "range": "± 0.012783720357568053"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.FullGameplaySessionFlow",
            "value": 61.00465439260006,
            "unit": "ns",
            "range": "± 1.232530608214721"
          }
        ]
      },
      {
        "commit": {
          "author": {
            "name": "Jonas Kamsker",
            "username": "JKamsker",
            "email": "11245306+JKamsker@users.noreply.github.com"
          },
          "committer": {
            "name": "GitHub",
            "username": "web-flow",
            "email": "noreply@github.com"
          },
          "id": "ec8edae10d50bb55af60508c812739371f94983a",
          "message": "Merge pull request #1563 from JKamsker/fix/mutation-kernels-json\n\nKill surviving kernels-json mutants (mutation score 94.66% -> 100%)",
          "timestamp": "2026-11-19T12:25:44Z",
          "url": "https://github.com/JKamsker/DotBoxD/commit/ec8edae10d50bb55af60508c812739371f94983a"
        },
        "date": 1796054257259,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.ParseFrameOnly",
            "value": 11.744402109086513,
            "unit": "ns",
            "range": "± 0.0675369294552627"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.FrameRequest",
            "value": 324.6024156570435,
            "unit": "ns",
            "range": "± 0.8984056892514215"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.DeserializeArgument",
            "value": 139.78279420733452,
            "unit": "ns",
            "range": "± 0.27472439914378394"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: False)",
            "value": 10205.82841796875,
            "unit": "ns",
            "range": "± 664.7214537650826"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: True)",
            "value": 8686.666069878473,
            "unit": "ns",
            "range": "± 526.6936634779354"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.RpcTelemetryBenchmarks.SuccessfulRequestWithoutListeners",
            "value": 1.9835233010351658,
            "unit": "ns",
            "range": "± 0.008323701209389852"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 10)",
            "value": 1185188.4578125,
            "unit": "ns",
            "range": "± 27640.59427101902"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 100)",
            "value": 10028165.440972222,
            "unit": "ns",
            "range": "± 105582.86187138176"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 500)",
            "value": 77592002.43333334,
            "unit": "ns",
            "range": "± 2276562.4453510246"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.SingleStreamUpload",
            "value": 25.32932061288092,
            "unit": "ns",
            "range": "± 0.07728337619095428"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.TwoStreamUpload",
            "value": 26.430424500256777,
            "unit": "ns",
            "range": "± 0.08963191942347586"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.RegisterPlayerFlow",
            "value": 15.210373332103094,
            "unit": "ns",
            "range": "± 0.036954291407661925"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.GetPlayerStateFlow",
            "value": 9.629514528645409,
            "unit": "ns",
            "range": "± 0.014616339512351976"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MovePlayerFlow",
            "value": 19.71552402973175,
            "unit": "ns",
            "range": "± 0.03416819485061683"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.PerformActionFlow",
            "value": 17.097623705863953,
            "unit": "ns",
            "range": "± 0.015710650667141713"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MissingPlayerFailureFlow",
            "value": 8.319419882363743,
            "unit": "ns",
            "range": "± 0.010246135149450195"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.VoidHeartbeatFlow",
            "value": 1.9474469050765038,
            "unit": "ns",
            "range": "± 0.015960003637198152"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.FullGameplaySessionFlow",
            "value": 84.28066016568079,
            "unit": "ns",
            "range": "± 0.11300365240460389"
          }
        ]
      },
      {
        "commit": {
          "author": {
            "name": "Jonas Kamsker",
            "username": "JKamsker",
            "email": "11245306+JKamsker@users.noreply.github.com"
          },
          "committer": {
            "name": "GitHub",
            "username": "web-flow",
            "email": "noreply@github.com"
          },
          "id": "ec8edae10d50bb55af60508c812739371f94983a",
          "message": "Merge pull request #1563 from JKamsker/fix/mutation-kernels-json\n\nKill surviving kernels-json mutants (mutation score 94.66% -> 100%)",
          "timestamp": "2026-11-19T12:25:44Z",
          "url": "https://github.com/JKamsker/DotBoxD/commit/ec8edae10d50bb55af60508c812739371f94983a"
        },
        "date": 1796658811063,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.ParseFrameOnly",
            "value": 10.123472270369529,
            "unit": "ns",
            "range": "± 0.026411298048960873"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.FrameRequest",
            "value": 262.1903919114007,
            "unit": "ns",
            "range": "± 0.2755459787456099"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.DeserializeArgument",
            "value": 111.75185803174972,
            "unit": "ns",
            "range": "± 0.2737583139882793"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: False)",
            "value": 7852.739727783203,
            "unit": "ns",
            "range": "± 340.39986079445885"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: True)",
            "value": 6842.589796278212,
            "unit": "ns",
            "range": "± 142.8822854667458"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.RpcTelemetryBenchmarks.SuccessfulRequestWithoutListeners",
            "value": 1.9908039830625057,
            "unit": "ns",
            "range": "± 0.0066958559545270534"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 10)",
            "value": 994129.9518229166,
            "unit": "ns",
            "range": "± 6708.899637926648"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 100)",
            "value": 8382501.28125,
            "unit": "ns",
            "range": "± 133830.48347725839"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 500)",
            "value": 68634774.9,
            "unit": "ns",
            "range": "± 2330546.6823438783"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.SingleStreamUpload",
            "value": 22.02604161798954,
            "unit": "ns",
            "range": "± 0.9093074413202661"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.TwoStreamUpload",
            "value": 23.280259393983417,
            "unit": "ns",
            "range": "± 0.19683164706708914"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.RegisterPlayerFlow",
            "value": 11.964323912560939,
            "unit": "ns",
            "range": "± 0.011561605107656879"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.GetPlayerStateFlow",
            "value": 8.325510121881962,
            "unit": "ns",
            "range": "± 0.01654570674501882"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MovePlayerFlow",
            "value": 16.319363358947967,
            "unit": "ns",
            "range": "± 0.018006807940084215"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.PerformActionFlow",
            "value": 14.269353455967373,
            "unit": "ns",
            "range": "± 0.005039881893270617"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MissingPlayerFailureFlow",
            "value": 7.027700864606434,
            "unit": "ns",
            "range": "± 0.005228068820963782"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.VoidHeartbeatFlow",
            "value": 1.9592648107144568,
            "unit": "ns",
            "range": "± 0.0019311073229527356"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.FullGameplaySessionFlow",
            "value": 65.50516151057349,
            "unit": "ns",
            "range": "± 0.009964357114426168"
          }
        ]
      },
      {
        "commit": {
          "author": {
            "name": "Jonas Kamsker",
            "username": "JKamsker",
            "email": "11245306+JKamsker@users.noreply.github.com"
          },
          "committer": {
            "name": "GitHub",
            "username": "web-flow",
            "email": "noreply@github.com"
          },
          "id": "7018959e6c6f9189a22cfb6554118dca6de24691",
          "message": "Merge pull request #1607 from JKamsker/codex/query-rpc-cache-improvements-20261212\n\nPreserve query precision and compiled lookups, and support reviewed RPC baselines",
          "timestamp": "2026-12-12T22:41:43Z",
          "url": "https://github.com/JKamsker/DotBoxD/commit/7018959e6c6f9189a22cfb6554118dca6de24691"
        },
        "date": 1797283386609,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.ParseFrameOnly",
            "value": 13.494643580168486,
            "unit": "ns",
            "range": "± 0.012341797235263368"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.FrameRequest",
            "value": 404.61964173316954,
            "unit": "ns",
            "range": "± 2.1996611130883488"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.DeserializeArgument",
            "value": 164.61151303185358,
            "unit": "ns",
            "range": "± 0.12169873019130288"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: False)",
            "value": 10963.221911621094,
            "unit": "ns",
            "range": "± 1895.8380239333874"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: True)",
            "value": 8870.265856933594,
            "unit": "ns",
            "range": "± 1672.487726186397"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.RpcTelemetryBenchmarks.SuccessfulRequestWithoutListeners",
            "value": 2.8244132416115866,
            "unit": "ns",
            "range": "± 0.038974749565966645"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 10)",
            "value": 1208678.556640625,
            "unit": "ns",
            "range": "± 8740.317522735733"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 100)",
            "value": 12720618.559375,
            "unit": "ns",
            "range": "± 129115.15098420327"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 500)",
            "value": 79727870.30000001,
            "unit": "ns",
            "range": "± 2328743.3139207065"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.SingleStreamUpload",
            "value": 21.736128464341164,
            "unit": "ns",
            "range": "± 0.18445908082974663"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.TwoStreamUpload",
            "value": 22.717566248774528,
            "unit": "ns",
            "range": "± 0.28495687309198675"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.RegisterPlayerFlow",
            "value": 17.904018352429073,
            "unit": "ns",
            "range": "± 0.10102931967215865"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.GetPlayerStateFlow",
            "value": 12.191503170132638,
            "unit": "ns",
            "range": "± 0.04065030897067804"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MovePlayerFlow",
            "value": 23.6844941675663,
            "unit": "ns",
            "range": "± 0.030065680185766278"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.PerformActionFlow",
            "value": 19.271726535426247,
            "unit": "ns",
            "range": "± 0.04554860489797692"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MissingPlayerFailureFlow",
            "value": 10.494965872830814,
            "unit": "ns",
            "range": "± 0.039540723587518166"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.VoidHeartbeatFlow",
            "value": 4.263082357744376,
            "unit": "ns",
            "range": "± 0.026996777597514537"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.FullGameplaySessionFlow",
            "value": 92.93583807680342,
            "unit": "ns",
            "range": "± 0.0516543184781894"
          }
        ]
      },
      {
        "commit": {
          "author": {
            "name": "Jonas Kamsker",
            "username": "JKamsker",
            "email": "11245306+JKamsker@users.noreply.github.com"
          },
          "committer": {
            "name": "GitHub",
            "username": "web-flow",
            "email": "noreply@github.com"
          },
          "id": "9eb6bc586b24e9b8d14125c84dcdc6daa2b78918",
          "message": "Merge pull request #1614 from JKamsker/fix/1609-hardening\n\nHarden worker isolation, capability authorization and brokered I/O (#1609 follow-up)",
          "timestamp": "2026-12-15T12:26:16Z",
          "url": "https://github.com/JKamsker/DotBoxD/commit/9eb6bc586b24e9b8d14125c84dcdc6daa2b78918"
        },
        "date": 1797855408342,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.ParseFrameOnly",
            "value": 9.926832102239132,
            "unit": "ns",
            "range": "± 0.016186649587499914"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.FrameRequest",
            "value": 257.3193227648735,
            "unit": "ns",
            "range": "± 0.1103377873366469"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.DeserializeArgument",
            "value": 111.40918537378312,
            "unit": "ns",
            "range": "± 0.23783341256338625"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: False)",
            "value": 8093.438027954102,
            "unit": "ns",
            "range": "± 206.53684753305166"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: True)",
            "value": 6177.362112426757,
            "unit": "ns",
            "range": "± 114.85302135865926"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.RpcTelemetryBenchmarks.SuccessfulRequestWithoutListeners",
            "value": 1.978001209596793,
            "unit": "ns",
            "range": "± 0.002463524588924412"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 10)",
            "value": 960799.269921875,
            "unit": "ns",
            "range": "± 10758.30206555511"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 100)",
            "value": 7799913.321875,
            "unit": "ns",
            "range": "± 89096.0683816053"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 500)",
            "value": 55822697,
            "unit": "ns",
            "range": "± 1413662.5965794697"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.SingleStreamUpload",
            "value": 22.515807145171696,
            "unit": "ns",
            "range": "± 0.4033315264788377"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.TwoStreamUpload",
            "value": 21.37134486734867,
            "unit": "ns",
            "range": "± 0.612045043281213"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.RegisterPlayerFlow",
            "value": 11.485944791138172,
            "unit": "ns",
            "range": "± 0.026840321037328287"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.GetPlayerStateFlow",
            "value": 8.623986642062665,
            "unit": "ns",
            "range": "± 0.010861328009455997"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MovePlayerFlow",
            "value": 16.114948388602997,
            "unit": "ns",
            "range": "± 0.02835390444924296"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.PerformActionFlow",
            "value": 14.355858936905861,
            "unit": "ns",
            "range": "± 0.039941372733158634"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MissingPlayerFailureFlow",
            "value": 7.0610233202576635,
            "unit": "ns",
            "range": "± 0.01548204919260737"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.VoidHeartbeatFlow",
            "value": 1.9653396780292194,
            "unit": "ns",
            "range": "± 0.004229883038578928"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.FullGameplaySessionFlow",
            "value": 66.78976045846939,
            "unit": "ns",
            "range": "± 0.0724512037777735"
          }
        ]
      },
      {
        "commit": {
          "author": {
            "name": "Jonas Kamsker",
            "username": "JKamsker",
            "email": "11245306+JKamsker@users.noreply.github.com"
          },
          "committer": {
            "name": "GitHub",
            "username": "web-flow",
            "email": "noreply@github.com"
          },
          "id": "32e880c4940d600470afdb743396deb13981027b",
          "message": "Merge pull request #1691: Merge 18 reviewed pull requests (1673 to 1690)\n\nMerge 18 reviewed pull requests (1673 to 1690)",
          "timestamp": "2026-12-26T02:56:22Z",
          "url": "https://github.com/JKamsker/DotBoxD/commit/32e880c4940d600470afdb743396deb13981027b"
        },
        "date": 1798465131605,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.ParseFrameOnly",
            "value": 13.097594618797302,
            "unit": "ns",
            "range": "± 0.03915491833609859"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.FrameRequest",
            "value": 415.9860426902771,
            "unit": "ns",
            "range": "± 2.2333552651305526"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.FramingBenchmarks.DeserializeArgument",
            "value": 164.99508354067802,
            "unit": "ns",
            "range": "± 0.6903527074973876"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: False)",
            "value": 13288.20711669922,
            "unit": "ns",
            "range": "± 1179.039026878872"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.PeerRoundTripBenchmarks.MovePlayerAsync(EndToEndLowAllocationProfile: True)",
            "value": 8892.73617553711,
            "unit": "ns",
            "range": "± 712.6435850292442"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.RpcTelemetryBenchmarks.SuccessfulRequestWithoutListeners",
            "value": 2.8107759290271335,
            "unit": "ns",
            "range": "± 0.009274332315145248"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 10)",
            "value": 1242542.3578125,
            "unit": "ns",
            "range": "± 34660.53720583646"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 100)",
            "value": 12624180.5828125,
            "unit": "ns",
            "range": "± 125048.35648468512"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ServiceGeneratorScaleBenchmarks.RunGenerators(ContractCount: 500)",
            "value": 76009491.9,
            "unit": "ns",
            "range": "± 3230268.4561731075"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.SingleStreamUpload",
            "value": 21.69039189517498,
            "unit": "ns",
            "range": "± 0.22714665867676065"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.StreamedArgumentProxyBenchmarks.TwoStreamUpload",
            "value": 23.159134101867675,
            "unit": "ns",
            "range": "± 0.17006183498591584"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.RegisterPlayerFlow",
            "value": 17.60148811671469,
            "unit": "ns",
            "range": "± 0.11483489836448113"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.GetPlayerStateFlow",
            "value": 12.458281733095646,
            "unit": "ns",
            "range": "± 0.2818057057766202"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MovePlayerFlow",
            "value": 23.62865073978901,
            "unit": "ns",
            "range": "± 0.023030948740023698"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.PerformActionFlow",
            "value": 19.31942507624626,
            "unit": "ns",
            "range": "± 0.14751639638856234"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.MissingPlayerFailureFlow",
            "value": 10.473888696895706,
            "unit": "ns",
            "range": "± 0.02994987843781159"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.VoidHeartbeatFlow",
            "value": 4.309628462046385,
            "unit": "ns",
            "range": "± 0.047707954607370144"
          },
          {
            "name": "DotBoxD.Services.Benchmarks.Benchmarks.ZeroAllocUserFlowBenchmarks.FullGameplaySessionFlow",
            "value": 94.05160258710384,
            "unit": "ns",
            "range": "± 0.018128288791539306"
          }
        ]
      }
    ]
  }
}