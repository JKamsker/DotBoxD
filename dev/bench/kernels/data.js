window.BENCHMARK_DATA = {
  "lastUpdate": 1797855411692,
  "repoUrl": "https://github.com/JKamsker/DotBoxD",
  "entries": {
    "DotBoxD.Kernels Benchmarks": [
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
        "date": 1783929459964,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 1)",
            "value": 32984.12654622396,
            "unit": "ns",
            "range": "± 393.80922689701185"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 10)",
            "value": 69627.72200520833,
            "unit": "ns",
            "range": "± 7368.992104796495"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 100)",
            "value": 551666.71875,
            "unit": "ns",
            "range": "± 63182.06987370271"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 100)",
            "value": 3282.0359789530435,
            "unit": "ns",
            "range": "± 1.6012856461885527"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 100)",
            "value": 2706.5,
            "unit": "ns",
            "range": "± 32.357379374726875"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 1000)",
            "value": 35286.52824910482,
            "unit": "ns",
            "range": "± 208.9184244130902"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 1000)",
            "value": 2763.1666666666665,
            "unit": "ns",
            "range": "± 51.86842327788009"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 10000)",
            "value": 650723.5289713541,
            "unit": "ns",
            "range": "± 32695.663172166915"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 10000)",
            "value": 3049.6666666666665,
            "unit": "ns",
            "range": "± 168.46463526014395"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 1)",
            "value": 52793,
            "unit": "ns",
            "range": "± 2958.1999594347913"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 10)",
            "value": 187084.66666666666,
            "unit": "ns",
            "range": "± 18329.746052068844"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 1000)",
            "value": 11298394.833333334,
            "unit": "ns",
            "range": "± 193258.96932699744"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 1)",
            "value": 51774.166666666664,
            "unit": "ns",
            "range": "± 3613.4432793850983"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 10)",
            "value": 163796.66666666666,
            "unit": "ns",
            "range": "± 4684.282264481223"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 1000)",
            "value": 12108424,
            "unit": "ns",
            "range": "± 264049.64633757796"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 1)",
            "value": 79013.83333333333,
            "unit": "ns",
            "range": "± 17545.830112403724"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 10)",
            "value": 182202.83333333334,
            "unit": "ns",
            "range": "± 22917.517892069667"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 1000)",
            "value": 12261896.166666666,
            "unit": "ns",
            "range": "± 37567.314747441465"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 1)",
            "value": 99104.5,
            "unit": "ns",
            "range": "± 2956.247452430192"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 10)",
            "value": 1165469.3333333333,
            "unit": "ns",
            "range": "± 12887.686539225468"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 1000)",
            "value": 66981143.833333336,
            "unit": "ns",
            "range": "± 554285.3317104228"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Interpreter.InterpreterExpressionBenchmarks.ExecuteArithmeticLoopAsync(Iterations: 100)",
            "value": 5744.288040161133,
            "unit": "ns",
            "range": "± 24.078831182094763"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Interpreter.InterpreterExpressionBenchmarks.ExecuteArithmeticLoopAsync(Iterations: 10000)",
            "value": 58384.00478108724,
            "unit": "ns",
            "range": "± 163.54892529021654"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: False)",
            "value": 11289.849426269531,
            "unit": "ns",
            "range": "± 3106.358153757385"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: False)",
            "value": 12689.808319091797,
            "unit": "ns",
            "range": "± 4877.252509761021"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: True)",
            "value": 9172.572428385416,
            "unit": "ns",
            "range": "± 1691.2264696371699"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: True)",
            "value": 11373.29502360026,
            "unit": "ns",
            "range": "± 2900.1939655339656"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: False)",
            "value": 67960.47249348958,
            "unit": "ns",
            "range": "± 4204.826604131857"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: False)",
            "value": 67977.10286458333,
            "unit": "ns",
            "range": "± 11629.749352429015"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: True)",
            "value": 62441.46590169271,
            "unit": "ns",
            "range": "± 5487.12687850874"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: True)",
            "value": 56806.22412109375,
            "unit": "ns",
            "range": "± 1701.2912944760753"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.MessagePackPayloadBenchmarks.SerializeStructPayload",
            "value": 53.74439130226771,
            "unit": "ns",
            "range": "± 0.07857268996094467"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.MessagePackPayloadBenchmarks.DeserializeStructPayload",
            "value": 60.08595448732376,
            "unit": "ns",
            "range": "± 0.8576328304047606"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Int32)",
            "value": 9.625718702872595,
            "unit": "ns",
            "range": "± 0.008560108933848393"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Int32)",
            "value": 61.097641269365944,
            "unit": "ns",
            "range": "± 0.137598931966265"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Int32)",
            "value": 24.351501554250717,
            "unit": "ns",
            "range": "± 0.027737813951058954"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Int32)",
            "value": 60.23312842845917,
            "unit": "ns",
            "range": "± 0.19597083348960317"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: String)",
            "value": 22.921970466772716,
            "unit": "ns",
            "range": "± 0.017537235974950625"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: String)",
            "value": 92.58240932226181,
            "unit": "ns",
            "range": "± 0.2940333321387192"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: String)",
            "value": 48.898159861564636,
            "unit": "ns",
            "range": "± 0.13730280410753526"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: String)",
            "value": 118.77836684385936,
            "unit": "ns",
            "range": "± 0.34874718343573224"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Enum)",
            "value": 9.98744821548462,
            "unit": "ns",
            "range": "± 0.005190955341369131"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Enum)",
            "value": 60.05091071128845,
            "unit": "ns",
            "range": "± 0.2155282010023347"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Enum)",
            "value": 24.818885306517284,
            "unit": "ns",
            "range": "± 0.031487131316982525"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Enum)",
            "value": 59.585757394631706,
            "unit": "ns",
            "range": "± 0.15036879573340708"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: ListInt32)",
            "value": 66.27066729466121,
            "unit": "ns",
            "range": "± 0.4959245508084519"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: ListInt32)",
            "value": 377.70551840464276,
            "unit": "ns",
            "range": "± 0.5143965329720349"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: ListInt32)",
            "value": 59.28191224733988,
            "unit": "ns",
            "range": "± 0.9550923431579381"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: ListInt32)",
            "value": 441.37539037068683,
            "unit": "ns",
            "range": "± 1.1711195681147004"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Dto)",
            "value": 44.33350890874863,
            "unit": "ns",
            "range": "± 0.047307328591573834"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Dto)",
            "value": 228.4238204161326,
            "unit": "ns",
            "range": "± 2.687861126811683"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Dto)",
            "value": 63.281366765499115,
            "unit": "ns",
            "range": "± 0.2071057546450824"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Dto)",
            "value": 266.31859318415326,
            "unit": "ns",
            "range": "± 1.0966505020282051"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: AnonymousDto)",
            "value": 44.84267549713453,
            "unit": "ns",
            "range": "± 0.6808479447183491"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: AnonymousDto)",
            "value": 430.1012355486552,
            "unit": "ns",
            "range": "± 0.4083962146459254"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: AnonymousDto)",
            "value": 76.01930906375249,
            "unit": "ns",
            "range": "± 0.0914402229027097"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: AnonymousDto)",
            "value": 514.9740708669027,
            "unit": "ns",
            "range": "± 0.9356841150305827"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: WholeEvent)",
            "value": 50.48886528611183,
            "unit": "ns",
            "range": "± 0.049182722967259764"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: WholeEvent)",
            "value": 281.54311259587604,
            "unit": "ns",
            "range": "± 0.41929027417001646"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: WholeEvent)",
            "value": 53.30931484699249,
            "unit": "ns",
            "range": "± 0.13864164790371855"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: WholeEvent)",
            "value": 342.659206867218,
            "unit": "ns",
            "range": "± 0.4210457762499899"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 100, DuplicateLiterals: False)",
            "value": 289800.5904947917,
            "unit": "ns",
            "range": "± 922.1556994328919"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 100, DuplicateLiterals: True)",
            "value": 1285601.2604166667,
            "unit": "ns",
            "range": "± 49737.71386892571"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 1000, DuplicateLiterals: False)",
            "value": 3121084.2799479165,
            "unit": "ns",
            "range": "± 26211.760798135867"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 1000, DuplicateLiterals: True)",
            "value": 94312409,
            "unit": "ns",
            "range": "± 967018.4831233837"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 5000, DuplicateLiterals: False)",
            "value": 16607002.78125,
            "unit": "ns",
            "range": "± 132853.17716766495"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 5000, DuplicateLiterals: True)",
            "value": 2287556505,
            "unit": "ns",
            "range": "± 22946743.975144688"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 100)",
            "value": 13551311.630208334,
            "unit": "ns",
            "range": "± 2445515.9358516107"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 1000)",
            "value": 98825108.55555557,
            "unit": "ns",
            "range": "± 2598464.8035463938"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 10000)",
            "value": 1275587269.3333333,
            "unit": "ns",
            "range": "± 18949754.229725022"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 10)",
            "value": 619801.4791666666,
            "unit": "ns",
            "range": "± 11226.817155148818"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 100)",
            "value": 2634477.5572916665,
            "unit": "ns",
            "range": "± 5711.18091775925"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 500)",
            "value": 11636288.854166666,
            "unit": "ns",
            "range": "± 75652.69042571943"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.OneProperty",
            "value": 12.783688952525457,
            "unit": "ns",
            "range": "± 0.620297110029151"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.FiveProperties",
            "value": 39.084828515847526,
            "unit": "ns",
            "range": "± 0.11218811861829249"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.TwentyProperties",
            "value": 201.9754297733307,
            "unit": "ns",
            "range": "± 5.601457039512383"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.GetSettings(Iterations: 1000)",
            "value": 253951.65364583334,
            "unit": "ns",
            "range": "± 638.2449432022806"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.SetSettings(Iterations: 1000)",
            "value": 285263.19124348956,
            "unit": "ns",
            "range": "± 346.7145886389661"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.GetSettings(Iterations: 100000)",
            "value": 25212672.03125,
            "unit": "ns",
            "range": "± 24652.036954060713"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.SetSettings(Iterations: 100000)",
            "value": 27150128.895833332,
            "unit": "ns",
            "range": "± 51272.679477772595"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 100)",
            "value": 110347.06001790364,
            "unit": "ns",
            "range": "± 312.32028078299373"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 1000)",
            "value": 1088369.1217447917,
            "unit": "ns",
            "range": "± 9684.45558863097"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 10000)",
            "value": 11968003.427083334,
            "unit": "ns",
            "range": "± 323190.5937111438"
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
        "date": 1785139841404,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 1)",
            "value": 34546.045084635414,
            "unit": "ns",
            "range": "± 4802.7910316065"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 10)",
            "value": 69571.01302083333,
            "unit": "ns",
            "range": "± 10218.403823314364"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 100)",
            "value": 481051.8072916667,
            "unit": "ns",
            "range": "± 36500.25324925319"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 100)",
            "value": 3335.267717997233,
            "unit": "ns",
            "range": "± 2.5442534191846735"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 100)",
            "value": 2885.6666666666665,
            "unit": "ns",
            "range": "± 106.2089136246734"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 1000)",
            "value": 32434.015279134113,
            "unit": "ns",
            "range": "± 180.18364396561037"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 1000)",
            "value": 3097.5,
            "unit": "ns",
            "range": "± 515.2931204664002"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 10000)",
            "value": 583043.46875,
            "unit": "ns",
            "range": "± 20162.231909956947"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 10000)",
            "value": 3539.3333333333335,
            "unit": "ns",
            "range": "± 166.5332799572906"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 1)",
            "value": 62514.166666666664,
            "unit": "ns",
            "range": "± 14669.733205935729"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 10)",
            "value": 155477.66666666666,
            "unit": "ns",
            "range": "± 14911.820154941961"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 1000)",
            "value": 10670567,
            "unit": "ns",
            "range": "± 31583.547125045978"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 1)",
            "value": 50454.5,
            "unit": "ns",
            "range": "± 43.58898943540674"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 10)",
            "value": 143936.33333333334,
            "unit": "ns",
            "range": "± 1492.349936621211"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 1000)",
            "value": 10948979,
            "unit": "ns",
            "range": "± 133326.8333419796"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 1)",
            "value": 51397.833333333336,
            "unit": "ns",
            "range": "± 480.07534130939626"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 10)",
            "value": 180285.33333333334,
            "unit": "ns",
            "range": "± 23483.502982590424"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 1000)",
            "value": 11755872.666666666,
            "unit": "ns",
            "range": "± 117932.12248718893"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 1)",
            "value": 89247.66666666667,
            "unit": "ns",
            "range": "± 1006.2724945725851"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 10)",
            "value": 1269497.3333333333,
            "unit": "ns",
            "range": "± 214093.23326376604"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 1000)",
            "value": 63897732.666666664,
            "unit": "ns",
            "range": "± 289307.5419019237"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Interpreter.InterpreterExpressionBenchmarks.ExecuteArithmeticLoopAsync(Iterations: 100)",
            "value": 21047.133728027344,
            "unit": "ns",
            "range": "± 15.958906112209855"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Interpreter.InterpreterExpressionBenchmarks.ExecuteArithmeticLoopAsync(Iterations: 10000)",
            "value": 59139.33504231771,
            "unit": "ns",
            "range": "± 58.83652549712261"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: False)",
            "value": 12170.662913004557,
            "unit": "ns",
            "range": "± 1884.2936168506114"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: False)",
            "value": 10406.557332356771,
            "unit": "ns",
            "range": "± 1717.9268498334245"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: True)",
            "value": 12131.041259765625,
            "unit": "ns",
            "range": "± 60.98870189228249"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: True)",
            "value": 10823.797190348307,
            "unit": "ns",
            "range": "± 3516.398542666107"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: False)",
            "value": 49718.9491780599,
            "unit": "ns",
            "range": "± 947.4798544271058"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: False)",
            "value": 64815.507080078125,
            "unit": "ns",
            "range": "± 7229.9160530603995"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: True)",
            "value": 47679.50459798177,
            "unit": "ns",
            "range": "± 408.4428338893801"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: True)",
            "value": 47671.07627360026,
            "unit": "ns",
            "range": "± 440.29503164520673"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.MessagePackPayloadBenchmarks.SerializeStructPayload",
            "value": 42.65458460648855,
            "unit": "ns",
            "range": "± 0.014760285441187132"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.MessagePackPayloadBenchmarks.DeserializeStructPayload",
            "value": 57.68820955355962,
            "unit": "ns",
            "range": "± 0.02299777555711828"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Int32)",
            "value": 9.633878752589226,
            "unit": "ns",
            "range": "± 0.014837428700093195"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Int32)",
            "value": 50.698847572008766,
            "unit": "ns",
            "range": "± 0.02416959120959287"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Int32)",
            "value": 21.355493744214375,
            "unit": "ns",
            "range": "± 0.0055487886800095285"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Int32)",
            "value": 55.0237038731575,
            "unit": "ns",
            "range": "± 0.08406268006394171"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: String)",
            "value": 22.95258727669716,
            "unit": "ns",
            "range": "± 0.03960683692003344"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: String)",
            "value": 95.7326091726621,
            "unit": "ns",
            "range": "± 0.2139515395803465"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: String)",
            "value": 46.05330206950506,
            "unit": "ns",
            "range": "± 0.16118402611096286"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: String)",
            "value": 118.35599223772685,
            "unit": "ns",
            "range": "± 0.30087792186819773"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Enum)",
            "value": 9.626634786526362,
            "unit": "ns",
            "range": "± 0.03494426247787033"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Enum)",
            "value": 50.82380204399427,
            "unit": "ns",
            "range": "± 0.15142523329338523"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Enum)",
            "value": 19.82344577709834,
            "unit": "ns",
            "range": "± 0.1071580005690204"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Enum)",
            "value": 55.22651787598928,
            "unit": "ns",
            "range": "± 0.06476512766428646"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: ListInt32)",
            "value": 59.704211592674255,
            "unit": "ns",
            "range": "± 0.03341640543068017"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: ListInt32)",
            "value": 337.96657609939575,
            "unit": "ns",
            "range": "± 0.24450943607819572"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: ListInt32)",
            "value": 53.00055482983589,
            "unit": "ns",
            "range": "± 0.4284094495305792"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: ListInt32)",
            "value": 464.73568391799927,
            "unit": "ns",
            "range": "± 1.48082094889337"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Dto)",
            "value": 44.52953040599823,
            "unit": "ns",
            "range": "± 0.061304525102206985"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Dto)",
            "value": 232.06443436940512,
            "unit": "ns",
            "range": "± 0.5785170551949577"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Dto)",
            "value": 59.8580459356308,
            "unit": "ns",
            "range": "± 0.2018788972446022"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Dto)",
            "value": 275.77432521184284,
            "unit": "ns",
            "range": "± 2.534584942634552"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: AnonymousDto)",
            "value": 44.186767826477684,
            "unit": "ns",
            "range": "± 0.061407912681814295"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: AnonymousDto)",
            "value": 418.9172968864441,
            "unit": "ns",
            "range": "± 2.5885639068072948"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: AnonymousDto)",
            "value": 78.98278552293777,
            "unit": "ns",
            "range": "± 0.41404464750210057"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: AnonymousDto)",
            "value": 484.17371400197345,
            "unit": "ns",
            "range": "± 1.5576888522260013"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: WholeEvent)",
            "value": 50.85050365328789,
            "unit": "ns",
            "range": "± 0.10371819870459213"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: WholeEvent)",
            "value": 285.5386633872986,
            "unit": "ns",
            "range": "± 0.8445142080405311"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: WholeEvent)",
            "value": 60.39009610811869,
            "unit": "ns",
            "range": "± 0.21537444231158073"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: WholeEvent)",
            "value": 336.8381573359172,
            "unit": "ns",
            "range": "± 0.34567454949748355"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 100, DuplicateLiterals: False)",
            "value": 280816.3287760417,
            "unit": "ns",
            "range": "± 2211.264098124166"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 100, DuplicateLiterals: True)",
            "value": 1164541.7317708333,
            "unit": "ns",
            "range": "± 2810.2682646102526"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 1000, DuplicateLiterals: False)",
            "value": 3054705.2747395835,
            "unit": "ns",
            "range": "± 26334.40339425275"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 1000, DuplicateLiterals: True)",
            "value": 88746435.16666667,
            "unit": "ns",
            "range": "± 729243.0642636125"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 5000, DuplicateLiterals: False)",
            "value": 15496695.197916666,
            "unit": "ns",
            "range": "± 548536.714006763"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 5000, DuplicateLiterals: True)",
            "value": 2125965746.3333333,
            "unit": "ns",
            "range": "± 7498860.828251271"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 100)",
            "value": 13100463.177083334,
            "unit": "ns",
            "range": "± 3524195.5522030327"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 1000)",
            "value": 115269160.55555554,
            "unit": "ns",
            "range": "± 5781537.495342582"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 10000)",
            "value": 1264317377.6666667,
            "unit": "ns",
            "range": "± 22662703.137543"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 10)",
            "value": 594464.716796875,
            "unit": "ns",
            "range": "± 14309.897078672733"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 100)",
            "value": 2555058.8645833335,
            "unit": "ns",
            "range": "± 37909.02676187174"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 500)",
            "value": 10586343.442708334,
            "unit": "ns",
            "range": "± 17799.454633618185"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.OneProperty",
            "value": 11.51790569225947,
            "unit": "ns",
            "range": "± 0.01651690297886936"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.FiveProperties",
            "value": 37.4463839729627,
            "unit": "ns",
            "range": "± 0.07570550727910691"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.TwentyProperties",
            "value": 182.9610169728597,
            "unit": "ns",
            "range": "± 0.8859358401199872"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.GetSettings(Iterations: 1000)",
            "value": 252504.7001953125,
            "unit": "ns",
            "range": "± 730.1274845790925"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.SetSettings(Iterations: 1000)",
            "value": 268801.0055338542,
            "unit": "ns",
            "range": "± 1874.7836624114175"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.GetSettings(Iterations: 100000)",
            "value": 23477353.0625,
            "unit": "ns",
            "range": "± 101191.6142332547"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.SetSettings(Iterations: 100000)",
            "value": 28210242.125,
            "unit": "ns",
            "range": "± 6575.226844054983"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 100)",
            "value": 108022.47875976562,
            "unit": "ns",
            "range": "± 934.7549585209122"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 1000)",
            "value": 1079292.0221354167,
            "unit": "ns",
            "range": "± 5932.732581303593"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 10000)",
            "value": 11863051.9375,
            "unit": "ns",
            "range": "± 243370.0552821974"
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
        "date": 1785744413603,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 1)",
            "value": 30252.259847005207,
            "unit": "ns",
            "range": "± 155.68916902377453"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 10)",
            "value": 67724.9287109375,
            "unit": "ns",
            "range": "± 10897.062886152089"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 100)",
            "value": 502685.64453125,
            "unit": "ns",
            "range": "± 49210.77563137655"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 100)",
            "value": 3252.2655283610025,
            "unit": "ns",
            "range": "± 1.860797322702318"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 100)",
            "value": 2950.8333333333335,
            "unit": "ns",
            "range": "± 151.52667531934216"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 1000)",
            "value": 33551.40757242838,
            "unit": "ns",
            "range": "± 536.0345246968632"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 1000)",
            "value": 3945.8333333333335,
            "unit": "ns",
            "range": "± 1871.3592208160712"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 10000)",
            "value": 605249.9401041666,
            "unit": "ns",
            "range": "± 14913.69709992019"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 10000)",
            "value": 3499.6666666666665,
            "unit": "ns",
            "range": "± 215.12864368403697"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 1)",
            "value": 55203.166666666664,
            "unit": "ns",
            "range": "± 2896.3201365410787"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 10)",
            "value": 147009.83333333334,
            "unit": "ns",
            "range": "± 2593.8898074770514"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 1000)",
            "value": 10607187,
            "unit": "ns",
            "range": "± 168025.89044251485"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 1)",
            "value": 52061.666666666664,
            "unit": "ns",
            "range": "± 1197.348877033479"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 10)",
            "value": 168268.16666666666,
            "unit": "ns",
            "range": "± 22610.359801058745"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 1000)",
            "value": 10990594.5,
            "unit": "ns",
            "range": "± 69363.63931484564"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 1)",
            "value": 53970.833333333336,
            "unit": "ns",
            "range": "± 10065.861728303908"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 10)",
            "value": 152673.83333333334,
            "unit": "ns",
            "range": "± 2205.0923639007356"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 1000)",
            "value": 11615909.833333334,
            "unit": "ns",
            "range": "± 40739.70753863279"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 1)",
            "value": 108696.16666666667,
            "unit": "ns",
            "range": "± 12788.194256161943"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 10)",
            "value": 1095063.6666666667,
            "unit": "ns",
            "range": "± 5363.032755198623"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 1000)",
            "value": 64669776.5,
            "unit": "ns",
            "range": "± 342639.7625261843"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Interpreter.InterpreterExpressionBenchmarks.ExecuteArithmeticLoopAsync(Iterations: 100)",
            "value": 21143.534220377605,
            "unit": "ns",
            "range": "± 19.926369383599305"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Interpreter.InterpreterExpressionBenchmarks.ExecuteArithmeticLoopAsync(Iterations: 10000)",
            "value": 62219.13065592448,
            "unit": "ns",
            "range": "± 20.66735969743876"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: False)",
            "value": 7306.2021077473955,
            "unit": "ns",
            "range": "± 647.7171912007537"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: False)",
            "value": 11628.166147867838,
            "unit": "ns",
            "range": "± 931.2719135472091"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: True)",
            "value": 12183.852478027344,
            "unit": "ns",
            "range": "± 444.15802384403486"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: True)",
            "value": 8511.524892171225,
            "unit": "ns",
            "range": "± 1477.2510261253326"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: False)",
            "value": 50530.168131510414,
            "unit": "ns",
            "range": "± 628.602374238147"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: False)",
            "value": 54145.08154296875,
            "unit": "ns",
            "range": "± 414.4651480149858"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: True)",
            "value": 58385.38427734375,
            "unit": "ns",
            "range": "± 3574.8413509952"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: True)",
            "value": 63664.244384765625,
            "unit": "ns",
            "range": "± 9723.159888773278"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.MessagePackPayloadBenchmarks.SerializeStructPayload",
            "value": 41.510551035404205,
            "unit": "ns",
            "range": "± 0.16996502807513178"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.MessagePackPayloadBenchmarks.DeserializeStructPayload",
            "value": 57.39630897839864,
            "unit": "ns",
            "range": "± 0.03128907588252721"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Int32)",
            "value": 9.636336470643679,
            "unit": "ns",
            "range": "± 0.048506380553025176"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Int32)",
            "value": 50.851847410202026,
            "unit": "ns",
            "range": "± 0.054050696297391794"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Int32)",
            "value": 21.276957829793293,
            "unit": "ns",
            "range": "± 0.8937494108280634"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Int32)",
            "value": 55.64770629008611,
            "unit": "ns",
            "range": "± 0.13483477814961053"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: String)",
            "value": 22.81806356708209,
            "unit": "ns",
            "range": "± 0.011544066016628718"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: String)",
            "value": 95.95688851674397,
            "unit": "ns",
            "range": "± 0.3615933904998202"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: String)",
            "value": 46.81143254041672,
            "unit": "ns",
            "range": "± 0.10911240917774004"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: String)",
            "value": 117.4996988773346,
            "unit": "ns",
            "range": "± 0.46860305197358787"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Enum)",
            "value": 9.811734015742937,
            "unit": "ns",
            "range": "± 0.06466928683500948"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Enum)",
            "value": 51.03586630026499,
            "unit": "ns",
            "range": "± 0.5037588889789621"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Enum)",
            "value": 19.776597797870636,
            "unit": "ns",
            "range": "± 0.04345137027075027"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Enum)",
            "value": 55.65523520112038,
            "unit": "ns",
            "range": "± 0.0069221828070793415"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: ListInt32)",
            "value": 59.937124927838646,
            "unit": "ns",
            "range": "± 0.06544528677227658"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: ListInt32)",
            "value": 344.4631042480469,
            "unit": "ns",
            "range": "± 1.9202986150730645"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: ListInt32)",
            "value": 53.55881452560425,
            "unit": "ns",
            "range": "± 0.15568151194249777"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: ListInt32)",
            "value": 431.8938461939494,
            "unit": "ns",
            "range": "± 2.389496420930803"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Dto)",
            "value": 44.74962924917539,
            "unit": "ns",
            "range": "± 0.08912333852181446"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Dto)",
            "value": 228.3943912188212,
            "unit": "ns",
            "range": "± 1.156674413791549"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Dto)",
            "value": 58.97706260283788,
            "unit": "ns",
            "range": "± 0.18003596092407556"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Dto)",
            "value": 276.96609433492023,
            "unit": "ns",
            "range": "± 0.8026132223736183"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: AnonymousDto)",
            "value": 44.123633613189064,
            "unit": "ns",
            "range": "± 0.04020142495021044"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: AnonymousDto)",
            "value": 452.6212256749471,
            "unit": "ns",
            "range": "± 0.8683203236368375"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: AnonymousDto)",
            "value": 74.26033294200897,
            "unit": "ns",
            "range": "± 0.4039483843250894"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: AnonymousDto)",
            "value": 471.86972363789874,
            "unit": "ns",
            "range": "± 2.7854468192600144"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: WholeEvent)",
            "value": 50.85700731476148,
            "unit": "ns",
            "range": "± 0.11362422485671488"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: WholeEvent)",
            "value": 291.8839602470398,
            "unit": "ns",
            "range": "± 1.4824313101847897"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: WholeEvent)",
            "value": 63.193798422813416,
            "unit": "ns",
            "range": "± 0.23671157556829805"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: WholeEvent)",
            "value": 344.14790503184,
            "unit": "ns",
            "range": "± 3.787097230146342"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 100, DuplicateLiterals: False)",
            "value": 287539.5095214844,
            "unit": "ns",
            "range": "± 1069.0316722588811"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 100, DuplicateLiterals: True)",
            "value": 1232402.8971354167,
            "unit": "ns",
            "range": "± 54530.386982681295"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 1000, DuplicateLiterals: False)",
            "value": 3174792.8645833335,
            "unit": "ns",
            "range": "± 2217.8938030839113"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 1000, DuplicateLiterals: True)",
            "value": 95293543.44444443,
            "unit": "ns",
            "range": "± 1260278.7002758598"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 5000, DuplicateLiterals: False)",
            "value": 16309457.614583334,
            "unit": "ns",
            "range": "± 568232.4981326145"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 5000, DuplicateLiterals: True)",
            "value": 2172802093.6666665,
            "unit": "ns",
            "range": "± 12776041.29863223"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 100)",
            "value": 17304237.223958332,
            "unit": "ns",
            "range": "± 4467582.4285550155"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 1000)",
            "value": 115267777.55555554,
            "unit": "ns",
            "range": "± 6060954.226653626"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 10000)",
            "value": 1299763793.3333333,
            "unit": "ns",
            "range": "± 14283690.75567202"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 10)",
            "value": 596685.720703125,
            "unit": "ns",
            "range": "± 38066.23108097078"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 100)",
            "value": 2496689.6627604165,
            "unit": "ns",
            "range": "± 6928.8674919508585"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 500)",
            "value": 10720389.911458334,
            "unit": "ns",
            "range": "± 15331.895723018311"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.OneProperty",
            "value": 11.939256797234217,
            "unit": "ns",
            "range": "± 0.1530720288419995"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.FiveProperties",
            "value": 39.24753963947296,
            "unit": "ns",
            "range": "± 0.23655916484513453"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.TwentyProperties",
            "value": 199.4675660530726,
            "unit": "ns",
            "range": "± 3.853149375209651"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.GetSettings(Iterations: 1000)",
            "value": 237985.1922200521,
            "unit": "ns",
            "range": "± 44.20131747165186"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.SetSettings(Iterations: 1000)",
            "value": 277779.77587890625,
            "unit": "ns",
            "range": "± 818.0821610563258"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.GetSettings(Iterations: 100000)",
            "value": 24769436.822916668,
            "unit": "ns",
            "range": "± 55095.741237141476"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.SetSettings(Iterations: 100000)",
            "value": 28009252.25,
            "unit": "ns",
            "range": "± 362037.0254742587"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 100)",
            "value": 112140.74271647136,
            "unit": "ns",
            "range": "± 2261.4375761582264"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 1000)",
            "value": 1082997.728515625,
            "unit": "ns",
            "range": "± 20042.889358574936"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 10000)",
            "value": 12304340.09375,
            "unit": "ns",
            "range": "± 189439.1521949052"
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
        "date": 1786341750284,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 1)",
            "value": 35046.1796875,
            "unit": "ns",
            "range": "± 6514.097419656515"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 10)",
            "value": 64608.469401041664,
            "unit": "ns",
            "range": "± 8197.350900955305"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 100)",
            "value": 518784.6666666667,
            "unit": "ns",
            "range": "± 62124.602970392145"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 100)",
            "value": 3467.3234214782715,
            "unit": "ns",
            "range": "± 2.2700289618576908"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 100)",
            "value": 2842.5,
            "unit": "ns",
            "range": "± 324.2653234621303"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 1000)",
            "value": 32281.75341796875,
            "unit": "ns",
            "range": "± 25.326486777228233"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 1000)",
            "value": 2846.6666666666665,
            "unit": "ns",
            "range": "± 319.5314277709367"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 10000)",
            "value": 576497.6181640625,
            "unit": "ns",
            "range": "± 6375.663126918569"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 10000)",
            "value": 3142,
            "unit": "ns",
            "range": "± 194.56875391490794"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 1)",
            "value": 49701.666666666664,
            "unit": "ns",
            "range": "± 2522.6512508337996"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 10)",
            "value": 141163,
            "unit": "ns",
            "range": "± 36539.33481879494"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 1000)",
            "value": 7657943,
            "unit": "ns",
            "range": "± 55482.93403380899"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 1)",
            "value": 50623.333333333336,
            "unit": "ns",
            "range": "± 2388.975582406261"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 10)",
            "value": 128967.66666666667,
            "unit": "ns",
            "range": "± 11918.908940558835"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 1000)",
            "value": 7960856,
            "unit": "ns",
            "range": "± 55146.39338161654"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 1)",
            "value": 51905.333333333336,
            "unit": "ns",
            "range": "± 755.5801303193019"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 10)",
            "value": 128099.5,
            "unit": "ns",
            "range": "± 5055.543887654423"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 1000)",
            "value": 8381202.666666667,
            "unit": "ns",
            "range": "± 64094.56579409313"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 1)",
            "value": 73311,
            "unit": "ns",
            "range": "± 1603.2769567357975"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 10)",
            "value": 856031.3333333334,
            "unit": "ns",
            "range": "± 59189.30559090327"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 1000)",
            "value": 49725737.666666664,
            "unit": "ns",
            "range": "± 397361.5819896701"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Interpreter.InterpreterExpressionBenchmarks.ExecuteArithmeticLoopAsync(Iterations: 100)",
            "value": 19883.756612141926,
            "unit": "ns",
            "range": "± 81.90278347283648"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Interpreter.InterpreterExpressionBenchmarks.ExecuteArithmeticLoopAsync(Iterations: 10000)",
            "value": 58710.88928222656,
            "unit": "ns",
            "range": "± 172.15628117707814"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: False)",
            "value": 12518.225036621094,
            "unit": "ns",
            "range": "± 3600.044176345931"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: False)",
            "value": 13262.905110677084,
            "unit": "ns",
            "range": "± 2306.555542996004"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: True)",
            "value": 11476.191345214844,
            "unit": "ns",
            "range": "± 997.783850730211"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: True)",
            "value": 10877.348754882812,
            "unit": "ns",
            "range": "± 1436.4744705621354"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: False)",
            "value": 51019.233418782555,
            "unit": "ns",
            "range": "± 1632.3891636580202"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: False)",
            "value": 49851.263610839844,
            "unit": "ns",
            "range": "± 557.3578495848285"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: True)",
            "value": 47578.955729166664,
            "unit": "ns",
            "range": "± 77.91724316797861"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: True)",
            "value": 45436.471842447914,
            "unit": "ns",
            "range": "± 1510.5647836439607"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.MessagePackPayloadBenchmarks.SerializeStructPayload",
            "value": 41.837194422880806,
            "unit": "ns",
            "range": "± 0.019243849641062554"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.MessagePackPayloadBenchmarks.DeserializeStructPayload",
            "value": 59.14456375439962,
            "unit": "ns",
            "range": "± 0.021041747890818724"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Int32)",
            "value": 10.698118701577187,
            "unit": "ns",
            "range": "± 0.02220318240148804"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Int32)",
            "value": 42.88746029138565,
            "unit": "ns",
            "range": "± 0.08141249291853399"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Int32)",
            "value": 28.071011672417324,
            "unit": "ns",
            "range": "± 0.049777084501127986"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Int32)",
            "value": 53.13508771856626,
            "unit": "ns",
            "range": "± 0.04932920837306955"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: String)",
            "value": 23.906221787134807,
            "unit": "ns",
            "range": "± 0.020477358156904504"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: String)",
            "value": 120.14538470904033,
            "unit": "ns",
            "range": "± 0.3988352488853663"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: String)",
            "value": 46.93514555692673,
            "unit": "ns",
            "range": "± 0.19038255977813034"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: String)",
            "value": 116.56403652826945,
            "unit": "ns",
            "range": "± 0.30663005935861537"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Enum)",
            "value": 10.710637867450714,
            "unit": "ns",
            "range": "± 0.009425176881710068"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Enum)",
            "value": 42.825454930464424,
            "unit": "ns",
            "range": "± 0.044473919791791855"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Enum)",
            "value": 28.09821531176567,
            "unit": "ns",
            "range": "± 0.12172862382830109"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Enum)",
            "value": 53.12382508317629,
            "unit": "ns",
            "range": "± 0.042514714518694284"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: ListInt32)",
            "value": 65.41519584258397,
            "unit": "ns",
            "range": "± 0.045898133838968576"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: ListInt32)",
            "value": 347.16099150975543,
            "unit": "ns",
            "range": "± 0.302355605953521"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: ListInt32)",
            "value": 53.59906395276388,
            "unit": "ns",
            "range": "± 0.058165844978643994"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: ListInt32)",
            "value": 393.2525358200073,
            "unit": "ns",
            "range": "± 0.4891417052668889"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Dto)",
            "value": 46.676737209161125,
            "unit": "ns",
            "range": "± 0.047872636901204885"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Dto)",
            "value": 255.12560558319092,
            "unit": "ns",
            "range": "± 1.9045001396076007"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Dto)",
            "value": 56.368688782056175,
            "unit": "ns",
            "range": "± 0.34378969792655456"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Dto)",
            "value": 297.2316756248474,
            "unit": "ns",
            "range": "± 0.9329090259070694"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: AnonymousDto)",
            "value": 46.794589598973594,
            "unit": "ns",
            "range": "± 0.02609377037602971"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: AnonymousDto)",
            "value": 385.14708216985065,
            "unit": "ns",
            "range": "± 0.5560232978376173"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: AnonymousDto)",
            "value": 74.97659516334534,
            "unit": "ns",
            "range": "± 0.1444020551274277"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: AnonymousDto)",
            "value": 430.0371265411377,
            "unit": "ns",
            "range": "± 1.2745877125112124"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: WholeEvent)",
            "value": 51.472707629203796,
            "unit": "ns",
            "range": "± 0.004187068630369115"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: WholeEvent)",
            "value": 328.3631354967753,
            "unit": "ns",
            "range": "± 0.72948086873372"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: WholeEvent)",
            "value": 52.14991839726766,
            "unit": "ns",
            "range": "± 0.2709223989939909"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: WholeEvent)",
            "value": 365.79856967926025,
            "unit": "ns",
            "range": "± 0.44895974524825744"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 100, DuplicateLiterals: False)",
            "value": 287823.5729166667,
            "unit": "ns",
            "range": "± 25405.8544645618"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 100, DuplicateLiterals: True)",
            "value": 1142770.7669270833,
            "unit": "ns",
            "range": "± 6098.300250341473"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 1000, DuplicateLiterals: False)",
            "value": 3063040.6953125,
            "unit": "ns",
            "range": "± 88478.21810804872"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 1000, DuplicateLiterals: True)",
            "value": 91945039.27777778,
            "unit": "ns",
            "range": "± 1482584.3141761739"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 5000, DuplicateLiterals: False)",
            "value": 15137264.401041666,
            "unit": "ns",
            "range": "± 815720.7316861072"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 5000, DuplicateLiterals: True)",
            "value": 2189179263.6666665,
            "unit": "ns",
            "range": "± 14846536.959789792"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 100)",
            "value": 6139395.380208333,
            "unit": "ns",
            "range": "± 1034752.7818420961"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 1000)",
            "value": 87897694.58333333,
            "unit": "ns",
            "range": "± 4070920.484909972"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 10000)",
            "value": 1342074596,
            "unit": "ns",
            "range": "± 19498124.540214732"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 10)",
            "value": 582730.0794270834,
            "unit": "ns",
            "range": "± 16708.58276353383"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 100)",
            "value": 2574446.259765625,
            "unit": "ns",
            "range": "± 6868.470584245173"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 500)",
            "value": 11259597.286458334,
            "unit": "ns",
            "range": "± 36180.44954191102"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.OneProperty",
            "value": 13.516664038101831,
            "unit": "ns",
            "range": "± 0.1544165894471531"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.FiveProperties",
            "value": 38.48727113008499,
            "unit": "ns",
            "range": "± 0.41158977179444234"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.TwentyProperties",
            "value": 144.59046280384064,
            "unit": "ns",
            "range": "± 1.5935798579978624"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.GetSettings(Iterations: 1000)",
            "value": 236118.51822916666,
            "unit": "ns",
            "range": "± 354.55993767414924"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.SetSettings(Iterations: 1000)",
            "value": 274121.86083984375,
            "unit": "ns",
            "range": "± 364.52910309284846"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.GetSettings(Iterations: 100000)",
            "value": 23664701.520833332,
            "unit": "ns",
            "range": "± 11810.872305198314"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.SetSettings(Iterations: 100000)",
            "value": 26431609.4375,
            "unit": "ns",
            "range": "± 12494.564316688566"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 100)",
            "value": 109968.98803710938,
            "unit": "ns",
            "range": "± 116.9712100477973"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 1000)",
            "value": 1112378.8567708333,
            "unit": "ns",
            "range": "± 2721.571086488019"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 10000)",
            "value": 11763808.75,
            "unit": "ns",
            "range": "± 128102.48503213815"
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
        "date": 1787548856145,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 1)",
            "value": 30519.475911458332,
            "unit": "ns",
            "range": "± 70.96679795104524"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 10)",
            "value": 65569.2734375,
            "unit": "ns",
            "range": "± 4407.199902578583"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 100)",
            "value": 553755.2994791666,
            "unit": "ns",
            "range": "± 50337.885961482665"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 100)",
            "value": 3255.1504287719727,
            "unit": "ns",
            "range": "± 4.018454473419257"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 100)",
            "value": 3276.6666666666665,
            "unit": "ns",
            "range": "± 712.814375088868"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 1000)",
            "value": 34198.4521891276,
            "unit": "ns",
            "range": "± 208.45566645401573"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 1000)",
            "value": 3742.3333333333335,
            "unit": "ns",
            "range": "± 631.2220950927917"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 10000)",
            "value": 675149.6712239584,
            "unit": "ns",
            "range": "± 68815.67275627088"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 10000)",
            "value": 5299.833333333333,
            "unit": "ns",
            "range": "± 1408.8173527229615"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 1)",
            "value": 79367.66666666667,
            "unit": "ns",
            "range": "± 3987.0075662498225"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 10)",
            "value": 145948.16666666666,
            "unit": "ns",
            "range": "± 2070.370578745103"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 1000)",
            "value": 11426727.333333334,
            "unit": "ns",
            "range": "± 34701.86888819294"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 1)",
            "value": 52256.5,
            "unit": "ns",
            "range": "± 3528.667028780131"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 10)",
            "value": 153859.33333333334,
            "unit": "ns",
            "range": "± 2940.5853725633156"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 1000)",
            "value": 11540988,
            "unit": "ns",
            "range": "± 88702.41909328065"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 1)",
            "value": 51655.333333333336,
            "unit": "ns",
            "range": "± 2806.3916927851205"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 10)",
            "value": 177412.83333333334,
            "unit": "ns",
            "range": "± 21987.29406574018"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 1000)",
            "value": 12248296.833333334,
            "unit": "ns",
            "range": "± 61307.73189682793"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 1)",
            "value": 96738.33333333333,
            "unit": "ns",
            "range": "± 2408.179879770889"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 10)",
            "value": 1151194.8333333333,
            "unit": "ns",
            "range": "± 7969.616071890373"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 1000)",
            "value": 66226560,
            "unit": "ns",
            "range": "± 4399643.96886714"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Interpreter.InterpreterExpressionBenchmarks.ExecuteArithmeticLoopAsync(Iterations: 100)",
            "value": 21530.601969401043,
            "unit": "ns",
            "range": "± 20.434204366051397"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Interpreter.InterpreterExpressionBenchmarks.ExecuteArithmeticLoopAsync(Iterations: 10000)",
            "value": 61842.40633138021,
            "unit": "ns",
            "range": "± 15.56748836558046"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: False)",
            "value": 7839.016143798828,
            "unit": "ns",
            "range": "± 1255.2916214431743"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: False)",
            "value": 14172.616973876953,
            "unit": "ns",
            "range": "± 1803.5490147788275"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: True)",
            "value": 5834.584615071614,
            "unit": "ns",
            "range": "± 106.03164173071782"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: True)",
            "value": 11252.077768961588,
            "unit": "ns",
            "range": "± 2605.239007024139"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: False)",
            "value": 61291.98445638021,
            "unit": "ns",
            "range": "± 4075.726927921548"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: False)",
            "value": 56018.471516927086,
            "unit": "ns",
            "range": "± 2651.0792296974214"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: True)",
            "value": 48487.78133138021,
            "unit": "ns",
            "range": "± 211.3628469506987"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: True)",
            "value": 57536.259765625,
            "unit": "ns",
            "range": "± 4449.3822410683115"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.MessagePackPayloadBenchmarks.SerializeStructPayload",
            "value": 41.47807624936104,
            "unit": "ns",
            "range": "± 0.031721925598706936"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.MessagePackPayloadBenchmarks.DeserializeStructPayload",
            "value": 57.53542401393255,
            "unit": "ns",
            "range": "± 0.11222350563084402"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Int32)",
            "value": 9.60647485156854,
            "unit": "ns",
            "range": "± 0.0440401694281082"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Int32)",
            "value": 51.425149182478584,
            "unit": "ns",
            "range": "± 0.041295971056653696"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Int32)",
            "value": 19.98169619838397,
            "unit": "ns",
            "range": "± 0.0524830831481353"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Int32)",
            "value": 55.510312070449196,
            "unit": "ns",
            "range": "± 0.07309078750522219"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: String)",
            "value": 22.997263600428898,
            "unit": "ns",
            "range": "± 0.07863341117218105"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: String)",
            "value": 99.09890697399776,
            "unit": "ns",
            "range": "± 0.18409807637010525"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: String)",
            "value": 54.23022259275118,
            "unit": "ns",
            "range": "± 0.01964902685556821"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: String)",
            "value": 115.48267936706543,
            "unit": "ns",
            "range": "± 0.18761595348634375"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Enum)",
            "value": 9.720309937993685,
            "unit": "ns",
            "range": "± 0.10636075750245635"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Enum)",
            "value": 50.86483017603556,
            "unit": "ns",
            "range": "± 0.021243279833079737"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Enum)",
            "value": 19.955380856990814,
            "unit": "ns",
            "range": "± 0.028733278295776966"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Enum)",
            "value": 55.7131170630455,
            "unit": "ns",
            "range": "± 0.03807139301330021"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: ListInt32)",
            "value": 60.53727956612905,
            "unit": "ns",
            "range": "± 0.16622936366609267"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: ListInt32)",
            "value": 344.439120610555,
            "unit": "ns",
            "range": "± 2.0538972072934025"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: ListInt32)",
            "value": 54.49776283899943,
            "unit": "ns",
            "range": "± 0.18981621771590124"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: ListInt32)",
            "value": 409.1381508509318,
            "unit": "ns",
            "range": "± 0.5063935246221697"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Dto)",
            "value": 43.902670760949455,
            "unit": "ns",
            "range": "± 0.026141144884067633"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Dto)",
            "value": 239.29558006922403,
            "unit": "ns",
            "range": "± 0.4841045501651129"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Dto)",
            "value": 61.26181278626124,
            "unit": "ns",
            "range": "± 0.17628687825317055"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Dto)",
            "value": 279.2647493680318,
            "unit": "ns",
            "range": "± 0.6070439505487819"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: AnonymousDto)",
            "value": 44.78096079826355,
            "unit": "ns",
            "range": "± 0.031175138330773254"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: AnonymousDto)",
            "value": 463.3686617215474,
            "unit": "ns",
            "range": "± 0.46506238576753545"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: AnonymousDto)",
            "value": 76.19145985444386,
            "unit": "ns",
            "range": "± 0.18912027662590392"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: AnonymousDto)",
            "value": 489.12215598424274,
            "unit": "ns",
            "range": "± 1.858894188323752"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: WholeEvent)",
            "value": 51.46030902862549,
            "unit": "ns",
            "range": "± 0.15321123104277723"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: WholeEvent)",
            "value": 304.19190581639606,
            "unit": "ns",
            "range": "± 0.4887702545759666"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: WholeEvent)",
            "value": 71.10766607522964,
            "unit": "ns",
            "range": "± 0.17520072548862095"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: WholeEvent)",
            "value": 347.17569907506305,
            "unit": "ns",
            "range": "± 0.4664855600150515"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 100, DuplicateLiterals: False)",
            "value": 288933.5651041667,
            "unit": "ns",
            "range": "± 2678.477972765267"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 100, DuplicateLiterals: True)",
            "value": 1254310.2604166667,
            "unit": "ns",
            "range": "± 43555.6950313184"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 1000, DuplicateLiterals: False)",
            "value": 3124124.390625,
            "unit": "ns",
            "range": "± 9807.151530512863"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 1000, DuplicateLiterals: True)",
            "value": 97331751.66666667,
            "unit": "ns",
            "range": "± 461959.59737441683"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 5000, DuplicateLiterals: False)",
            "value": 15940367.802083334,
            "unit": "ns",
            "range": "± 388235.2614743325"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 5000, DuplicateLiterals: True)",
            "value": 2250236438.6666665,
            "unit": "ns",
            "range": "± 5580782.396712878"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 100)",
            "value": 12213737.942708334,
            "unit": "ns",
            "range": "± 2636459.9813112593"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 1000)",
            "value": 112052426.66666667,
            "unit": "ns",
            "range": "± 8673905.212087812"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 10000)",
            "value": 1294816717.6666667,
            "unit": "ns",
            "range": "± 20231326.953732334"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 10)",
            "value": 633232.0475260416,
            "unit": "ns",
            "range": "± 9765.752309971787"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 100)",
            "value": 3012814.2786458335,
            "unit": "ns",
            "range": "± 175430.87569608283"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 500)",
            "value": 13607805.28125,
            "unit": "ns",
            "range": "± 32983.50118503334"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.OneProperty",
            "value": 12.770980219046274,
            "unit": "ns",
            "range": "± 0.04261688271045097"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.FiveProperties",
            "value": 39.24575763940811,
            "unit": "ns",
            "range": "± 0.030445865003825272"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.TwentyProperties",
            "value": 209.35295959313711,
            "unit": "ns",
            "range": "± 2.7563238957667346"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.GetSettings(Iterations: 1000)",
            "value": 273478.47900390625,
            "unit": "ns",
            "range": "± 2043.4033625466125"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.SetSettings(Iterations: 1000)",
            "value": 279356.83056640625,
            "unit": "ns",
            "range": "± 586.6867184388419"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.GetSettings(Iterations: 100000)",
            "value": 25738687.739583332,
            "unit": "ns",
            "range": "± 108330.63862181955"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.SetSettings(Iterations: 100000)",
            "value": 28265708.4375,
            "unit": "ns",
            "range": "± 44542.47748005855"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 100)",
            "value": 114209.81970214844,
            "unit": "ns",
            "range": "± 671.4390171899386"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 1000)",
            "value": 1145815.6588541667,
            "unit": "ns",
            "range": "± 3734.8196292891735"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 10000)",
            "value": 12146133.401041666,
            "unit": "ns",
            "range": "± 101473.67504109038"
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
        "date": 1788174582000,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 1)",
            "value": 17762.162475585938,
            "unit": "ns",
            "range": "± 123.26913100175611"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 10)",
            "value": 36242.935791015625,
            "unit": "ns",
            "range": "± 487.374708475873"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 100)",
            "value": 217641.07877604166,
            "unit": "ns",
            "range": "± 4249.267707352112"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 100)",
            "value": 2213.7938385009766,
            "unit": "ns",
            "range": "± 9.622787040731435"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 100)",
            "value": 2569.6666666666665,
            "unit": "ns",
            "range": "± 1441.4747078368505"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 1000)",
            "value": 24337.973114013672,
            "unit": "ns",
            "range": "± 57.17602523779636"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 1000)",
            "value": 3358.6666666666665,
            "unit": "ns",
            "range": "± 1098.490934570392"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 10000)",
            "value": 463107.35237630206,
            "unit": "ns",
            "range": "± 14655.98148369739"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 10000)",
            "value": 5781.5,
            "unit": "ns",
            "range": "± 675.3495391277024"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 1)",
            "value": 48955.166666666664,
            "unit": "ns",
            "range": "± 5042.956308886022"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 10)",
            "value": 109054.16666666667,
            "unit": "ns",
            "range": "± 7403.197439845389"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 1000)",
            "value": 6406594.5,
            "unit": "ns",
            "range": "± 21227.034484355085"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 1)",
            "value": 54299.666666666664,
            "unit": "ns",
            "range": "± 2072.7460851086735"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 10)",
            "value": 117433.33333333333,
            "unit": "ns",
            "range": "± 6887.647372893979"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 1000)",
            "value": 7140293.833333333,
            "unit": "ns",
            "range": "± 302176.2326347546"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 1)",
            "value": 57278.666666666664,
            "unit": "ns",
            "range": "± 11449.298683034403"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 10)",
            "value": 144260.16666666666,
            "unit": "ns",
            "range": "± 20952.88186224829"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 1000)",
            "value": 8092976.5,
            "unit": "ns",
            "range": "± 33938.152468866065"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 1)",
            "value": 88319.5,
            "unit": "ns",
            "range": "± 7843.720354525651"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 10)",
            "value": 548025.3333333334,
            "unit": "ns",
            "range": "± 30401.61463365611"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 1000)",
            "value": 40485025.833333336,
            "unit": "ns",
            "range": "± 281683.2766997951"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Interpreter.InterpreterExpressionBenchmarks.ExecuteArithmeticLoopAsync(Iterations: 100)",
            "value": 13811.91576131185,
            "unit": "ns",
            "range": "± 32.559699768823414"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Interpreter.InterpreterExpressionBenchmarks.ExecuteArithmeticLoopAsync(Iterations: 10000)",
            "value": 37396.59950764974,
            "unit": "ns",
            "range": "± 285.01181706779084"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: False)",
            "value": 7302.861221313477,
            "unit": "ns",
            "range": "± 60.749037540809894"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: False)",
            "value": 8304.398091634115,
            "unit": "ns",
            "range": "± 1424.6167316560513"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: True)",
            "value": 7979.8429768880205,
            "unit": "ns",
            "range": "± 2397.9711591099385"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: True)",
            "value": 8495.512471516928,
            "unit": "ns",
            "range": "± 575.0146158105869"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: False)",
            "value": 32110.59102376302,
            "unit": "ns",
            "range": "± 895.7489731379219"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: False)",
            "value": 31631.841796875,
            "unit": "ns",
            "range": "± 510.5275469801272"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: True)",
            "value": 31009.380004882812,
            "unit": "ns",
            "range": "± 990.6145586586651"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: True)",
            "value": 29802.40303548177,
            "unit": "ns",
            "range": "± 74.75814224049785"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.MessagePackPayloadBenchmarks.SerializeStructPayload",
            "value": 21.230554570754368,
            "unit": "ns",
            "range": "± 0.3582266523637688"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.MessagePackPayloadBenchmarks.DeserializeStructPayload",
            "value": 32.65819446245829,
            "unit": "ns",
            "range": "± 2.396175518867887"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Int32)",
            "value": 5.3547757764657335,
            "unit": "ns",
            "range": "± 0.1985566511944756"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Int32)",
            "value": 27.88595476746559,
            "unit": "ns",
            "range": "± 0.09091009748114448"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Int32)",
            "value": 10.354786684115728,
            "unit": "ns",
            "range": "± 0.11920196101480865"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Int32)",
            "value": 32.620125571886696,
            "unit": "ns",
            "range": "± 0.28866511307542647"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: String)",
            "value": 13.397163887818655,
            "unit": "ns",
            "range": "± 0.4253868882755506"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: String)",
            "value": 58.035496294498444,
            "unit": "ns",
            "range": "± 0.8393036169483737"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: String)",
            "value": 24.447341054677963,
            "unit": "ns",
            "range": "± 1.006454261915639"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: String)",
            "value": 69.90528996785481,
            "unit": "ns",
            "range": "± 0.504692375990963"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Enum)",
            "value": 5.183802768588066,
            "unit": "ns",
            "range": "± 0.04096720045684883"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Enum)",
            "value": 28.412488013505936,
            "unit": "ns",
            "range": "± 0.8804819350186142"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Enum)",
            "value": 11.357126181324324,
            "unit": "ns",
            "range": "± 0.018125256402058955"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Enum)",
            "value": 33.04425021012624,
            "unit": "ns",
            "range": "± 0.028550335486010207"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: ListInt32)",
            "value": 37.62142993013064,
            "unit": "ns",
            "range": "± 0.0645149737132181"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: ListInt32)",
            "value": 278.05980348587036,
            "unit": "ns",
            "range": "± 1.269121271328705"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: ListInt32)",
            "value": 25.918194741010666,
            "unit": "ns",
            "range": "± 0.3269822447701335"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: ListInt32)",
            "value": 297.9597867329915,
            "unit": "ns",
            "range": "± 13.787322839439502"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Dto)",
            "value": 25.891947050889332,
            "unit": "ns",
            "range": "± 0.7718458475883964"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Dto)",
            "value": 209.4445325533549,
            "unit": "ns",
            "range": "± 5.290754062277909"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Dto)",
            "value": 29.714614043633144,
            "unit": "ns",
            "range": "± 0.3957007352955454"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Dto)",
            "value": 203.42697294553122,
            "unit": "ns",
            "range": "± 2.0643580308475724"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: AnonymousDto)",
            "value": 25.60775724053383,
            "unit": "ns",
            "range": "± 0.009091811964285788"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: AnonymousDto)",
            "value": 306.60910352071124,
            "unit": "ns",
            "range": "± 6.253063593945488"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: AnonymousDto)",
            "value": 39.61646691958109,
            "unit": "ns",
            "range": "± 1.4260064360775107"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: AnonymousDto)",
            "value": 478.152404944102,
            "unit": "ns",
            "range": "± 10.645262745640819"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: WholeEvent)",
            "value": 29.230221788088482,
            "unit": "ns",
            "range": "± 0.20757045578083205"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: WholeEvent)",
            "value": 238.17833042144775,
            "unit": "ns",
            "range": "± 1.3271164344119588"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: WholeEvent)",
            "value": 26.408830672502518,
            "unit": "ns",
            "range": "± 1.835547508475992"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: WholeEvent)",
            "value": 264.9479570388794,
            "unit": "ns",
            "range": "± 2.1234033561428456"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 100, DuplicateLiterals: False)",
            "value": 187873.64249674478,
            "unit": "ns",
            "range": "± 2195.8258776290795"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 100, DuplicateLiterals: True)",
            "value": 802139.7651367188,
            "unit": "ns",
            "range": "± 21788.655674501315"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 1000, DuplicateLiterals: False)",
            "value": 1881940.974609375,
            "unit": "ns",
            "range": "± 52795.466238060966"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 1000, DuplicateLiterals: True)",
            "value": 59405581.583333336,
            "unit": "ns",
            "range": "± 2285084.9154210067"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 5000, DuplicateLiterals: False)",
            "value": 11662325.598958334,
            "unit": "ns",
            "range": "± 576323.0109821847"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 5000, DuplicateLiterals: True)",
            "value": 1406381929.3333333,
            "unit": "ns",
            "range": "± 7636600.886714346"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 100)",
            "value": 5765173.59375,
            "unit": "ns",
            "range": "± 243358.5371986898"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 1000)",
            "value": 61167215.06666666,
            "unit": "ns",
            "range": "± 3300537.2847474744"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 10000)",
            "value": 871070999,
            "unit": "ns",
            "range": "± 28884437.74877003"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 10)",
            "value": 350205.3509114583,
            "unit": "ns",
            "range": "± 1592.5325163931545"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 100)",
            "value": 1623166.0455729167,
            "unit": "ns",
            "range": "± 5711.172631616915"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 500)",
            "value": 7266624.057291667,
            "unit": "ns",
            "range": "± 293955.97104136733"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.OneProperty",
            "value": 8.788683533668518,
            "unit": "ns",
            "range": "± 0.48834355337173263"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.FiveProperties",
            "value": 22.862224886814754,
            "unit": "ns",
            "range": "± 0.569981905429309"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.TwentyProperties",
            "value": 79.40435940027237,
            "unit": "ns",
            "range": "± 3.2799326975109517"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.GetSettings(Iterations: 1000)",
            "value": 155509.85929361978,
            "unit": "ns",
            "range": "± 5478.925138315085"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.SetSettings(Iterations: 1000)",
            "value": 163215.94108072916,
            "unit": "ns",
            "range": "± 913.4419563776705"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.GetSettings(Iterations: 100000)",
            "value": 16742214.40625,
            "unit": "ns",
            "range": "± 333635.6277844101"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.SetSettings(Iterations: 100000)",
            "value": 16966491.072916668,
            "unit": "ns",
            "range": "± 67616.87864520257"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 100)",
            "value": 77908.5991414388,
            "unit": "ns",
            "range": "± 1149.949809703624"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 1000)",
            "value": 712766.1328125,
            "unit": "ns",
            "range": "± 29049.320043542528"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 10000)",
            "value": 8842133.994791666,
            "unit": "ns",
            "range": "± 297208.51250909147"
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
        "date": 1789380716741,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 1)",
            "value": 32835.229654947914,
            "unit": "ns",
            "range": "± 4449.134864378345"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 10)",
            "value": 72599.49495442708,
            "unit": "ns",
            "range": "± 12799.271105860422"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 100)",
            "value": 509647.2994791667,
            "unit": "ns",
            "range": "± 28484.674920977504"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 100)",
            "value": 3084.0710678100586,
            "unit": "ns",
            "range": "± 12.905884548050462"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 100)",
            "value": 4108.833333333333,
            "unit": "ns",
            "range": "± 1185.7260785414705"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 1000)",
            "value": 35530.27091471354,
            "unit": "ns",
            "range": "± 57.44999734294047"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 1000)",
            "value": 5425.833333333333,
            "unit": "ns",
            "range": "± 1696.3355603574823"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 10000)",
            "value": 604836.9998372396,
            "unit": "ns",
            "range": "± 17547.648046451246"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 10000)",
            "value": 4768.333333333333,
            "unit": "ns",
            "range": "± 375.84615647008195"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 1)",
            "value": 67665.66666666667,
            "unit": "ns",
            "range": "± 16165.714779536764"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 10)",
            "value": 148324.5,
            "unit": "ns",
            "range": "± 12596.064186879963"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 1000)",
            "value": 8971802.166666666,
            "unit": "ns",
            "range": "± 40094.12196735743"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 1)",
            "value": 62571.333333333336,
            "unit": "ns",
            "range": "± 9256.398669749124"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 10)",
            "value": 151809.66666666666,
            "unit": "ns",
            "range": "± 15803.211772716752"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 1000)",
            "value": 9560444.166666666,
            "unit": "ns",
            "range": "± 175696.14226081726"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 1)",
            "value": 68251.16666666667,
            "unit": "ns",
            "range": "± 24167.498946588024"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 10)",
            "value": 166466,
            "unit": "ns",
            "range": "± 20610.01098980784"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 1000)",
            "value": 9946051.333333334,
            "unit": "ns",
            "range": "± 198422.20797414117"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 1)",
            "value": 111655.33333333333,
            "unit": "ns",
            "range": "± 29043.927167883707"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 10)",
            "value": 748160.1666666666,
            "unit": "ns",
            "range": "± 50334.70804855566"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 1000)",
            "value": 53217856,
            "unit": "ns",
            "range": "± 448507.73228228744"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Interpreter.InterpreterExpressionBenchmarks.ExecuteArithmeticLoopAsync(Iterations: 100)",
            "value": 19016.779042561848,
            "unit": "ns",
            "range": "± 79.37404982256912"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Interpreter.InterpreterExpressionBenchmarks.ExecuteArithmeticLoopAsync(Iterations: 10000)",
            "value": 48373.716776529945,
            "unit": "ns",
            "range": "± 150.9464354720512"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: False)",
            "value": 8666.806193033854,
            "unit": "ns",
            "range": "± 1280.171973622633"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: False)",
            "value": 9603.573852539062,
            "unit": "ns",
            "range": "± 475.51020543920424"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: True)",
            "value": 9506.089599609375,
            "unit": "ns",
            "range": "± 1046.613289768847"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: True)",
            "value": 6818.156911214192,
            "unit": "ns",
            "range": "± 136.16166943224147"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: False)",
            "value": 40090.25919596354,
            "unit": "ns",
            "range": "± 1145.539920360977"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: False)",
            "value": 40166.78283691406,
            "unit": "ns",
            "range": "± 844.2042150164735"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: True)",
            "value": 37529.232259114586,
            "unit": "ns",
            "range": "± 368.53193037961097"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: True)",
            "value": 38731.98836263021,
            "unit": "ns",
            "range": "± 1264.8148663128952"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.MessagePackPayloadBenchmarks.SerializeStructPayload",
            "value": 27.684180041154224,
            "unit": "ns",
            "range": "± 0.06369281683014119"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.MessagePackPayloadBenchmarks.DeserializeStructPayload",
            "value": 39.52156317234039,
            "unit": "ns",
            "range": "± 0.20447482352476576"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Int32)",
            "value": 6.466274778048198,
            "unit": "ns",
            "range": "± 0.030707156000627497"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Int32)",
            "value": 39.96059544881185,
            "unit": "ns",
            "range": "± 0.06300458186283564"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Int32)",
            "value": 18.22067513068517,
            "unit": "ns",
            "range": "± 0.01168061813130319"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Int32)",
            "value": 52.66813598076502,
            "unit": "ns",
            "range": "± 0.561527251530746"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: String)",
            "value": 16.897656122843426,
            "unit": "ns",
            "range": "± 0.010863028165768623"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: String)",
            "value": 81.83778125047684,
            "unit": "ns",
            "range": "± 1.138188800634584"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: String)",
            "value": 35.61188447475433,
            "unit": "ns",
            "range": "± 0.0683123268337687"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: String)",
            "value": 97.39044276873271,
            "unit": "ns",
            "range": "± 0.12678877081830114"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Enum)",
            "value": 6.471616730093956,
            "unit": "ns",
            "range": "± 0.013655116067271855"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Enum)",
            "value": 44.24305502573649,
            "unit": "ns",
            "range": "± 0.17068000971104158"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Enum)",
            "value": 16.670356849829357,
            "unit": "ns",
            "range": "± 0.04703742077997545"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Enum)",
            "value": 47.25233666102091,
            "unit": "ns",
            "range": "± 0.09815041891427038"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: ListInt32)",
            "value": 49.34486413002014,
            "unit": "ns",
            "range": "± 0.20636756255692304"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: ListInt32)",
            "value": 343.5446767807007,
            "unit": "ns",
            "range": "± 1.2064277225575724"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: ListInt32)",
            "value": 39.96482437849045,
            "unit": "ns",
            "range": "± 0.15887774851992653"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: ListInt32)",
            "value": 408.27776114145917,
            "unit": "ns",
            "range": "± 3.380842178716075"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Dto)",
            "value": 32.633675614992775,
            "unit": "ns",
            "range": "± 0.06234023902138064"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Dto)",
            "value": 230.49157122770944,
            "unit": "ns",
            "range": "± 1.201995416221902"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Dto)",
            "value": 44.26234523455302,
            "unit": "ns",
            "range": "± 0.21274282880546705"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Dto)",
            "value": 263.78931919733685,
            "unit": "ns",
            "range": "± 1.601018054204959"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: AnonymousDto)",
            "value": 32.98726991812388,
            "unit": "ns",
            "range": "± 0.179954363037347"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: AnonymousDto)",
            "value": 401.7515427271525,
            "unit": "ns",
            "range": "± 6.124921922518453"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: AnonymousDto)",
            "value": 58.04879476626714,
            "unit": "ns",
            "range": "± 0.07199949982249254"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: AnonymousDto)",
            "value": 451.07191546758014,
            "unit": "ns",
            "range": "± 1.362110130087711"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: WholeEvent)",
            "value": 36.21541714668274,
            "unit": "ns",
            "range": "± 0.015991443329675413"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: WholeEvent)",
            "value": 319.1156126658122,
            "unit": "ns",
            "range": "± 0.7283950297118492"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: WholeEvent)",
            "value": 31.797520677248638,
            "unit": "ns",
            "range": "± 0.025324388705356495"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: WholeEvent)",
            "value": 355.47185786565143,
            "unit": "ns",
            "range": "± 2.233575144778962"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 100, DuplicateLiterals: False)",
            "value": 241438.45345052084,
            "unit": "ns",
            "range": "± 1007.369785957595"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 100, DuplicateLiterals: True)",
            "value": 1141723.162109375,
            "unit": "ns",
            "range": "± 27036.552128938576"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 1000, DuplicateLiterals: False)",
            "value": 2604622.6106770835,
            "unit": "ns",
            "range": "± 19652.707104778434"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 1000, DuplicateLiterals: True)",
            "value": 84569080.66666667,
            "unit": "ns",
            "range": "± 219842.11166785887"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 5000, DuplicateLiterals: False)",
            "value": 13421686.682291666,
            "unit": "ns",
            "range": "± 579629.8596349107"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 5000, DuplicateLiterals: True)",
            "value": 2052045316.6666667,
            "unit": "ns",
            "range": "± 6793486.373182943"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 100)",
            "value": 5543678.856770833,
            "unit": "ns",
            "range": "± 494276.8276626485"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 1000)",
            "value": 82638273.5,
            "unit": "ns",
            "range": "± 554386.7984367954"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 10000)",
            "value": 1149792679.3333333,
            "unit": "ns",
            "range": "± 17457669.124917"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 10)",
            "value": 516156.376953125,
            "unit": "ns",
            "range": "± 26129.85801203816"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 100)",
            "value": 2305568.6106770835,
            "unit": "ns",
            "range": "± 9465.215707888314"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 500)",
            "value": 10345437.682291666,
            "unit": "ns",
            "range": "± 169565.3144260044"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.OneProperty",
            "value": 11.700678239266077,
            "unit": "ns",
            "range": "± 0.07586033424402473"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.FiveProperties",
            "value": 36.18618073066076,
            "unit": "ns",
            "range": "± 0.22027843900765248"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.TwentyProperties",
            "value": 123.71826299031575,
            "unit": "ns",
            "range": "± 0.6364318063965442"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.GetSettings(Iterations: 1000)",
            "value": 218463.91007486978,
            "unit": "ns",
            "range": "± 283.6299541033925"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.SetSettings(Iterations: 1000)",
            "value": 250319.36881510416,
            "unit": "ns",
            "range": "± 2318.5703837057786"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.GetSettings(Iterations: 100000)",
            "value": 21676924.75,
            "unit": "ns",
            "range": "± 83002.18726773132"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.SetSettings(Iterations: 100000)",
            "value": 25576267.53125,
            "unit": "ns",
            "range": "± 61003.29986477454"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 100)",
            "value": 103521.95296223958,
            "unit": "ns",
            "range": "± 872.4942346282339"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 1000)",
            "value": 944482.314453125,
            "unit": "ns",
            "range": "± 6784.275250576075"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 10000)",
            "value": 9838943.390625,
            "unit": "ns",
            "range": "± 207167.12712727542"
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
        "date": 1790594120671,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 1)",
            "value": 31348.287923177082,
            "unit": "ns",
            "range": "± 379.46758713162234"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 10)",
            "value": 71096.41959635417,
            "unit": "ns",
            "range": "± 9047.51588380758"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 100)",
            "value": 531884.6171875,
            "unit": "ns",
            "range": "± 59740.47677002158"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 100)",
            "value": 3229.8834953308105,
            "unit": "ns",
            "range": "± 60.28931307862517"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 100)",
            "value": 2788.5,
            "unit": "ns",
            "range": "± 138.33654614742989"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 1000)",
            "value": 33487.080627441406,
            "unit": "ns",
            "range": "± 341.0046900375944"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 1000)",
            "value": 3276.1666666666665,
            "unit": "ns",
            "range": "± 274.6094196005179"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 10000)",
            "value": 623171.9622395834,
            "unit": "ns",
            "range": "± 28833.996722478267"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 10000)",
            "value": 3549.6666666666665,
            "unit": "ns",
            "range": "± 357.50571091009624"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 1)",
            "value": 54550.166666666664,
            "unit": "ns",
            "range": "± 3512.9284554817414"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 10)",
            "value": 166096.83333333334,
            "unit": "ns",
            "range": "± 20866.557845829135"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 1000)",
            "value": 11044428.333333334,
            "unit": "ns",
            "range": "± 28811.889947265405"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 1)",
            "value": 50528.333333333336,
            "unit": "ns",
            "range": "± 2720.2588724849948"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 10)",
            "value": 144249.33333333334,
            "unit": "ns",
            "range": "± 902.9741598369985"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 1000)",
            "value": 11039167,
            "unit": "ns",
            "range": "± 46494.742294156225"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 1)",
            "value": 62275.666666666664,
            "unit": "ns",
            "range": "± 7112.14780030149"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 10)",
            "value": 170201.33333333334,
            "unit": "ns",
            "range": "± 22806.693016159385"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 1000)",
            "value": 11437172,
            "unit": "ns",
            "range": "± 50925.31856552298"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 1)",
            "value": 105006.16666666667,
            "unit": "ns",
            "range": "± 2980.843225218887"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 10)",
            "value": 1138886.1666666667,
            "unit": "ns",
            "range": "± 31959.530195754338"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 1000)",
            "value": 75102792.33333333,
            "unit": "ns",
            "range": "± 4352787.587709322"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Interpreter.InterpreterExpressionBenchmarks.ExecuteArithmeticLoopAsync(Iterations: 100)",
            "value": 21473.18022664388,
            "unit": "ns",
            "range": "± 45.58627375856591"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Interpreter.InterpreterExpressionBenchmarks.ExecuteArithmeticLoopAsync(Iterations: 10000)",
            "value": 59820.889404296875,
            "unit": "ns",
            "range": "± 459.18310924470023"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: False)",
            "value": 9064.740854899088,
            "unit": "ns",
            "range": "± 1219.1499302791624"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: False)",
            "value": 11913.570119222006,
            "unit": "ns",
            "range": "± 1073.596829313013"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: True)",
            "value": 11051.635131835938,
            "unit": "ns",
            "range": "± 3141.8906411949147"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: True)",
            "value": 9435.002909342447,
            "unit": "ns",
            "range": "± 1434.0661220169031"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: False)",
            "value": 50138.942708333336,
            "unit": "ns",
            "range": "± 1625.8197517939223"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: False)",
            "value": 62755.72273763021,
            "unit": "ns",
            "range": "± 4056.591642896022"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: True)",
            "value": 57099.9619140625,
            "unit": "ns",
            "range": "± 5461.8802349885755"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: True)",
            "value": 49636.88553873698,
            "unit": "ns",
            "range": "± 780.8032410117913"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.MessagePackPayloadBenchmarks.SerializeStructPayload",
            "value": 42.00243051846822,
            "unit": "ns",
            "range": "± 0.052118209178019764"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.MessagePackPayloadBenchmarks.DeserializeStructPayload",
            "value": 57.76503372192383,
            "unit": "ns",
            "range": "± 0.03693767244073413"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Int32)",
            "value": 9.634185468157133,
            "unit": "ns",
            "range": "± 0.013841810170501392"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Int32)",
            "value": 55.45896238088608,
            "unit": "ns",
            "range": "± 0.007614495283936561"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Int32)",
            "value": 26.650702506303787,
            "unit": "ns",
            "range": "± 0.011522647344502514"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Int32)",
            "value": 65.85247075557709,
            "unit": "ns",
            "range": "± 0.1648839330699926"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: String)",
            "value": 23.007282892862957,
            "unit": "ns",
            "range": "± 0.12153923998581799"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: String)",
            "value": 101.17698762814204,
            "unit": "ns",
            "range": "± 0.2995822075248814"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: String)",
            "value": 54.681523551543556,
            "unit": "ns",
            "range": "± 0.16703670768550563"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: String)",
            "value": 123.79492004712422,
            "unit": "ns",
            "range": "± 0.516132045029196"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Enum)",
            "value": 9.651654064655304,
            "unit": "ns",
            "range": "± 0.004400086608884843"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Enum)",
            "value": 54.956811825434364,
            "unit": "ns",
            "range": "± 0.014656643905906513"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Enum)",
            "value": 28.09453870852788,
            "unit": "ns",
            "range": "± 0.017318324673348703"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Enum)",
            "value": 62.490256110827126,
            "unit": "ns",
            "range": "± 0.14336326275803932"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: ListInt32)",
            "value": 61.758234779040016,
            "unit": "ns",
            "range": "± 0.04157353275089906"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: ListInt32)",
            "value": 358.9237416585286,
            "unit": "ns",
            "range": "± 0.7161937610403156"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: ListInt32)",
            "value": 62.94809955358505,
            "unit": "ns",
            "range": "± 0.09080855501106287"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: ListInt32)",
            "value": 457.2605136235555,
            "unit": "ns",
            "range": "± 0.6416699944450981"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Dto)",
            "value": 44.1254134674867,
            "unit": "ns",
            "range": "± 0.10425782290783955"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Dto)",
            "value": 226.1750034491221,
            "unit": "ns",
            "range": "± 1.0145408397804165"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Dto)",
            "value": 68.70120745897293,
            "unit": "ns",
            "range": "± 0.08871953146310226"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Dto)",
            "value": 277.5073978106181,
            "unit": "ns",
            "range": "± 1.7137204870845582"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: AnonymousDto)",
            "value": 44.04142983754476,
            "unit": "ns",
            "range": "± 0.0833216995585309"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: AnonymousDto)",
            "value": 425.34160629908246,
            "unit": "ns",
            "range": "± 0.6944237386515053"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: AnonymousDto)",
            "value": 81.40841627120972,
            "unit": "ns",
            "range": "± 0.308921544584749"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: AnonymousDto)",
            "value": 539.9505093892416,
            "unit": "ns",
            "range": "± 3.074247457224641"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: WholeEvent)",
            "value": 50.675244212150574,
            "unit": "ns",
            "range": "± 0.04382723362019483"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: WholeEvent)",
            "value": 303.5270773569743,
            "unit": "ns",
            "range": "± 0.13628235682991355"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: WholeEvent)",
            "value": 57.64814803997675,
            "unit": "ns",
            "range": "± 0.11638547565774789"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: WholeEvent)",
            "value": 349.27756468455,
            "unit": "ns",
            "range": "± 0.38142415353597026"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 100, DuplicateLiterals: False)",
            "value": 293292.7975260417,
            "unit": "ns",
            "range": "± 1676.9977292508192"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 100, DuplicateLiterals: True)",
            "value": 1366775.2057291667,
            "unit": "ns",
            "range": "± 40796.482767752204"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 1000, DuplicateLiterals: False)",
            "value": 3118204.7591145835,
            "unit": "ns",
            "range": "± 14147.88172049113"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 1000, DuplicateLiterals: True)",
            "value": 102686379.5,
            "unit": "ns",
            "range": "± 493621.3199731146"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 5000, DuplicateLiterals: False)",
            "value": 16843914.6875,
            "unit": "ns",
            "range": "± 283136.7988147176"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 5000, DuplicateLiterals: True)",
            "value": 2237352192,
            "unit": "ns",
            "range": "± 29926867.76916186"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 100)",
            "value": 16687470.875,
            "unit": "ns",
            "range": "± 3780699.6774772783"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 1000)",
            "value": 108996550.66666667,
            "unit": "ns",
            "range": "± 1630784.4299185574"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 10000)",
            "value": 1290995460,
            "unit": "ns",
            "range": "± 17626649.049671665"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 10)",
            "value": 657997.455078125,
            "unit": "ns",
            "range": "± 14069.859257321648"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 100)",
            "value": 3047329.0885416665,
            "unit": "ns",
            "range": "± 134421.64117817403"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 500)",
            "value": 13517763.447916666,
            "unit": "ns",
            "range": "± 40592.32361103394"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.OneProperty",
            "value": 12.509993960460028,
            "unit": "ns",
            "range": "± 0.20578153330371682"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.FiveProperties",
            "value": 39.12336492538452,
            "unit": "ns",
            "range": "± 0.290325932763594"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.TwentyProperties",
            "value": 190.1960916519165,
            "unit": "ns",
            "range": "± 2.6664944533474304"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.GetSettings(Iterations: 1000)",
            "value": 279174.48063151044,
            "unit": "ns",
            "range": "± 1242.889807192835"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.SetSettings(Iterations: 1000)",
            "value": 375365.9514973958,
            "unit": "ns",
            "range": "± 323.5066950451386"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.GetSettings(Iterations: 100000)",
            "value": 25185765.635416668,
            "unit": "ns",
            "range": "± 31934.350146016317"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.SetSettings(Iterations: 100000)",
            "value": 36588704.76190477,
            "unit": "ns",
            "range": "± 91150.8096244653"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 100)",
            "value": 111973.88346354167,
            "unit": "ns",
            "range": "± 469.14605696352123"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 1000)",
            "value": 1103014.6686197917,
            "unit": "ns",
            "range": "± 11845.786450674694"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 10000)",
            "value": 11902932.473958334,
            "unit": "ns",
            "range": "± 194603.7960445337"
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
        "date": 1791201000011,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 1)",
            "value": 30637.473551432293,
            "unit": "ns",
            "range": "± 137.0413642204891"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 10)",
            "value": 61750.529622395836,
            "unit": "ns",
            "range": "± 2550.360979648481"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 100)",
            "value": 516668.1614583333,
            "unit": "ns",
            "range": "± 39294.86652663363"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 100)",
            "value": 3250.944107055664,
            "unit": "ns",
            "range": "± 2.4399374719377"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 100)",
            "value": 3012.6666666666665,
            "unit": "ns",
            "range": "± 101.15993936995679"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 1000)",
            "value": 32902.77293904623,
            "unit": "ns",
            "range": "± 185.83891568127396"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 1000)",
            "value": 3079.6666666666665,
            "unit": "ns",
            "range": "± 181.93497006714605"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 10000)",
            "value": 624088.958984375,
            "unit": "ns",
            "range": "± 41159.983541433816"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 10000)",
            "value": 2876,
            "unit": "ns",
            "range": "± 43.58898943540674"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 1)",
            "value": 52190.666666666664,
            "unit": "ns",
            "range": "± 2964.697848572993"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 10)",
            "value": 162132.5,
            "unit": "ns",
            "range": "± 15973.140830782155"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 1000)",
            "value": 10608484.666666666,
            "unit": "ns",
            "range": "± 78337.52292058598"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 1)",
            "value": 51289.333333333336,
            "unit": "ns",
            "range": "± 3780.144485774761"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 10)",
            "value": 152101.33333333334,
            "unit": "ns",
            "range": "± 3481.8301700877564"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 1000)",
            "value": 10926573.666666666,
            "unit": "ns",
            "range": "± 62040.27898336155"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 1)",
            "value": 68405,
            "unit": "ns",
            "range": "± 25920.69156099042"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 10)",
            "value": 159598.33333333334,
            "unit": "ns",
            "range": "± 3242.120036848317"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 1000)",
            "value": 11502151.166666666,
            "unit": "ns",
            "range": "± 28556.94304951658"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 1)",
            "value": 91656.16666666667,
            "unit": "ns",
            "range": "± 2271.043005610711"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 10)",
            "value": 1088113.5,
            "unit": "ns",
            "range": "± 4368.763097262199"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 1000)",
            "value": 70093380.5,
            "unit": "ns",
            "range": "± 2234388.985167757"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Interpreter.InterpreterExpressionBenchmarks.ExecuteArithmeticLoopAsync(Iterations: 100)",
            "value": 21328.237213134766,
            "unit": "ns",
            "range": "± 31.38525935562205"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Interpreter.InterpreterExpressionBenchmarks.ExecuteArithmeticLoopAsync(Iterations: 10000)",
            "value": 59042.584798177086,
            "unit": "ns",
            "range": "± 182.70258542762204"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: False)",
            "value": 10037.21044921875,
            "unit": "ns",
            "range": "± 1577.6895653956824"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: False)",
            "value": 14616.75942993164,
            "unit": "ns",
            "range": "± 4372.491938688849"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: True)",
            "value": 10088.320454915365,
            "unit": "ns",
            "range": "± 3365.585307824374"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: True)",
            "value": 10510.083902994791,
            "unit": "ns",
            "range": "± 2034.075755716115"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: False)",
            "value": 62388.3984375,
            "unit": "ns",
            "range": "± 4197.063495973445"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: False)",
            "value": 55133.42976888021,
            "unit": "ns",
            "range": "± 420.50727731335485"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: True)",
            "value": 49206.21476236979,
            "unit": "ns",
            "range": "± 1566.177112045835"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: True)",
            "value": 49794.564127604164,
            "unit": "ns",
            "range": "± 1633.0617089306006"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.MessagePackPayloadBenchmarks.SerializeStructPayload",
            "value": 41.446776390075684,
            "unit": "ns",
            "range": "± 0.09624413861768281"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.MessagePackPayloadBenchmarks.DeserializeStructPayload",
            "value": 57.38093254963557,
            "unit": "ns",
            "range": "± 0.025440350705378638"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Int32)",
            "value": 9.67158148686091,
            "unit": "ns",
            "range": "± 0.10507310483630215"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Int32)",
            "value": 61.7642662525177,
            "unit": "ns",
            "range": "± 0.016807404008719412"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Int32)",
            "value": 26.600513239701588,
            "unit": "ns",
            "range": "± 0.0024862434698413333"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Int32)",
            "value": 62.44965821504593,
            "unit": "ns",
            "range": "± 0.2906960537183086"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: String)",
            "value": 22.809389779965084,
            "unit": "ns",
            "range": "± 0.0782185107846096"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: String)",
            "value": 101.52254287401836,
            "unit": "ns",
            "range": "± 1.6119832451856213"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: String)",
            "value": 54.664558589458466,
            "unit": "ns",
            "range": "± 0.20209580137480007"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: String)",
            "value": 160.81124218304953,
            "unit": "ns",
            "range": "± 0.38216254749210515"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Enum)",
            "value": 9.67019759118557,
            "unit": "ns",
            "range": "± 0.03472527146339995"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Enum)",
            "value": 55.062696516513824,
            "unit": "ns",
            "range": "± 0.0074761358394666525"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Enum)",
            "value": 28.625199953715008,
            "unit": "ns",
            "range": "± 0.042380329483844674"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Enum)",
            "value": 61.49511454502741,
            "unit": "ns",
            "range": "± 0.016384730477877033"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: ListInt32)",
            "value": 62.87482555707296,
            "unit": "ns",
            "range": "± 0.04485501873441027"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: ListInt32)",
            "value": 358.7817077636719,
            "unit": "ns",
            "range": "± 1.3741096142356448"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: ListInt32)",
            "value": 64.27800154685974,
            "unit": "ns",
            "range": "± 0.5770671878537816"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: ListInt32)",
            "value": 445.0483624140422,
            "unit": "ns",
            "range": "± 2.1196287314223556"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Dto)",
            "value": 44.39469176530838,
            "unit": "ns",
            "range": "± 0.01835559526832629"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Dto)",
            "value": 229.45158608754477,
            "unit": "ns",
            "range": "± 1.1341602815562593"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Dto)",
            "value": 75.05330151319504,
            "unit": "ns",
            "range": "± 0.3435617607424867"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Dto)",
            "value": 275.72291072209674,
            "unit": "ns",
            "range": "± 5.1946098060373"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: AnonymousDto)",
            "value": 44.41896814107895,
            "unit": "ns",
            "range": "± 0.03919620592213622"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: AnonymousDto)",
            "value": 429.278657913208,
            "unit": "ns",
            "range": "± 0.09979343181791506"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: AnonymousDto)",
            "value": 82.8658728202184,
            "unit": "ns",
            "range": "± 0.2535542612034136"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: AnonymousDto)",
            "value": 490.5373640060425,
            "unit": "ns",
            "range": "± 2.7457079173085512"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: WholeEvent)",
            "value": 50.907465517520905,
            "unit": "ns",
            "range": "± 0.08141282617040982"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: WholeEvent)",
            "value": 287.53251791000366,
            "unit": "ns",
            "range": "± 2.2476559420256508"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: WholeEvent)",
            "value": 57.25757199525833,
            "unit": "ns",
            "range": "± 0.10509430340118607"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: WholeEvent)",
            "value": 336.1322735150655,
            "unit": "ns",
            "range": "± 1.1173687562080796"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 100, DuplicateLiterals: False)",
            "value": 289778.44547526044,
            "unit": "ns",
            "range": "± 1243.2027372389791"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 100, DuplicateLiterals: True)",
            "value": 1198837.6197916667,
            "unit": "ns",
            "range": "± 7314.156084883914"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 1000, DuplicateLiterals: False)",
            "value": 3114327.7330729165,
            "unit": "ns",
            "range": "± 44692.93091689646"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 1000, DuplicateLiterals: True)",
            "value": 92788649.94444446,
            "unit": "ns",
            "range": "± 858576.3470333624"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 5000, DuplicateLiterals: False)",
            "value": 16620031.864583334,
            "unit": "ns",
            "range": "± 484644.1514178336"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 5000, DuplicateLiterals: True)",
            "value": 2328602353.6666665,
            "unit": "ns",
            "range": "± 25008021.576767772"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 100)",
            "value": 13169421.541666666,
            "unit": "ns",
            "range": "± 1410801.906970155"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 1000)",
            "value": 111295517.66666667,
            "unit": "ns",
            "range": "± 14061366.093976086"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 10000)",
            "value": 1281672106,
            "unit": "ns",
            "range": "± 21450177.164903626"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 10)",
            "value": 634886.9622395834,
            "unit": "ns",
            "range": "± 5869.175306070297"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 100)",
            "value": 2974325.0833333335,
            "unit": "ns",
            "range": "± 153585.700303956"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 500)",
            "value": 12560801.963541666,
            "unit": "ns",
            "range": "± 26055.300851777625"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.OneProperty",
            "value": 12.10253777106603,
            "unit": "ns",
            "range": "± 0.2484884586458827"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.FiveProperties",
            "value": 37.8630156715711,
            "unit": "ns",
            "range": "± 0.3196068658700865"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.TwentyProperties",
            "value": 214.63574953873953,
            "unit": "ns",
            "range": "± 1.6524336071586392"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.GetSettings(Iterations: 1000)",
            "value": 245422.5480143229,
            "unit": "ns",
            "range": "± 270.7867800968755"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.SetSettings(Iterations: 1000)",
            "value": 376717.3942057292,
            "unit": "ns",
            "range": "± 2750.9197342780653"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.GetSettings(Iterations: 100000)",
            "value": 25663541.083333332,
            "unit": "ns",
            "range": "± 169073.4034058539"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.SetSettings(Iterations: 100000)",
            "value": 37090502.35714286,
            "unit": "ns",
            "range": "± 336394.70457596384"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 100)",
            "value": 111334.36836751302,
            "unit": "ns",
            "range": "± 1045.6137773894307"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 1000)",
            "value": 1079079.9348958333,
            "unit": "ns",
            "range": "± 20847.236075916233"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 10000)",
            "value": 11842645.552083334,
            "unit": "ns",
            "range": "± 86135.62551288339"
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
        "date": 1795446465918,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 1)",
            "value": 19055.783040364582,
            "unit": "ns",
            "range": "± 1018.6729342937363"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 10)",
            "value": 36098.969482421875,
            "unit": "ns",
            "range": "± 1478.218907975518"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 100)",
            "value": 227259.62662760416,
            "unit": "ns",
            "range": "± 5591.01402179784"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 100)",
            "value": 2062.2839444478354,
            "unit": "ns",
            "range": "± 13.493415366445701"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 100)",
            "value": 2686.1666666666665,
            "unit": "ns",
            "range": "± 809.9211895816367"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 1000)",
            "value": 25376.385009765625,
            "unit": "ns",
            "range": "± 1268.5774978607137"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 1000)",
            "value": 3602.6666666666665,
            "unit": "ns",
            "range": "± 1276.2845816405263"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 10000)",
            "value": 505070.6503092448,
            "unit": "ns",
            "range": "± 10635.872652893691"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 10000)",
            "value": 5177,
            "unit": "ns",
            "range": "± 1593.9473015128199"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 1)",
            "value": 58252.666666666664,
            "unit": "ns",
            "range": "± 14547.195754967117"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 10)",
            "value": 120093.5,
            "unit": "ns",
            "range": "± 16678.618138203175"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 1000)",
            "value": 6161731.666666667,
            "unit": "ns",
            "range": "± 70229.40200751628"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 1)",
            "value": 56664.666666666664,
            "unit": "ns",
            "range": "± 3798.3999701628754"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 10)",
            "value": 121688,
            "unit": "ns",
            "range": "± 17448.00845368892"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 1000)",
            "value": 6783436.666666667,
            "unit": "ns",
            "range": "± 18687.28183373209"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 1)",
            "value": 56622.5,
            "unit": "ns",
            "range": "± 6163.270803721024"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 10)",
            "value": 140188.83333333334,
            "unit": "ns",
            "range": "± 23093.093823334573"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 1000)",
            "value": 7319236.666666667,
            "unit": "ns",
            "range": "± 188650.2611191761"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 1)",
            "value": 87152.83333333333,
            "unit": "ns",
            "range": "± 7049.616041553847"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 10)",
            "value": 611388.5,
            "unit": "ns",
            "range": "± 33255.769108532135"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 1000)",
            "value": 45040608.833333336,
            "unit": "ns",
            "range": "± 2245280.136290867"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Interpreter.InterpreterExpressionBenchmarks.ExecuteArithmeticLoopAsync(Iterations: 100)",
            "value": 13160.624623616537,
            "unit": "ns",
            "range": "± 174.67386340463352"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Interpreter.InterpreterExpressionBenchmarks.ExecuteArithmeticLoopAsync(Iterations: 10000)",
            "value": 37539.139139811195,
            "unit": "ns",
            "range": "± 353.5623180963464"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: False)",
            "value": 7237.665799458821,
            "unit": "ns",
            "range": "± 331.2894613445821"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: False)",
            "value": 10222.50868733724,
            "unit": "ns",
            "range": "± 872.449271152376"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: True)",
            "value": 7027.7815348307295,
            "unit": "ns",
            "range": "± 1584.8949166457874"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: True)",
            "value": 8559.958048502604,
            "unit": "ns",
            "range": "± 1478.0797280509082"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: False)",
            "value": 29067.32334391276,
            "unit": "ns",
            "range": "± 4484.658777988379"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: False)",
            "value": 24564.787679036457,
            "unit": "ns",
            "range": "± 838.1745526790857"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: True)",
            "value": 22243.502075195312,
            "unit": "ns",
            "range": "± 2008.6976038670844"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: True)",
            "value": 23881.863688151043,
            "unit": "ns",
            "range": "± 1328.1586754254092"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.MessagePackPayloadBenchmarks.SerializeStructPayload",
            "value": 20.946153581142426,
            "unit": "ns",
            "range": "± 0.012500227317033156"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.MessagePackPayloadBenchmarks.DeserializeStructPayload",
            "value": 30.25986957550049,
            "unit": "ns",
            "range": "± 0.12468047470158569"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Int32)",
            "value": 5.160109959542751,
            "unit": "ns",
            "range": "± 0.006031223641846725"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Int32)",
            "value": 29.546367983023327,
            "unit": "ns",
            "range": "± 0.19237289096849008"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Int32)",
            "value": 14.905717665950457,
            "unit": "ns",
            "range": "± 1.2763742938457"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Int32)",
            "value": 35.71302575866381,
            "unit": "ns",
            "range": "± 0.0652728380294856"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: String)",
            "value": 13.792667532960573,
            "unit": "ns",
            "range": "± 0.8781212171379926"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: String)",
            "value": 59.25773727893829,
            "unit": "ns",
            "range": "± 0.17845028275731858"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: String)",
            "value": 27.15435794989268,
            "unit": "ns",
            "range": "± 0.6792856428640028"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: String)",
            "value": 74.2413319349289,
            "unit": "ns",
            "range": "± 0.5366405875128056"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Enum)",
            "value": 5.053391334911187,
            "unit": "ns",
            "range": "± 0.004051920587006742"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Enum)",
            "value": 31.380003660917282,
            "unit": "ns",
            "range": "± 0.28175146447327437"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Enum)",
            "value": 13.549489239851633,
            "unit": "ns",
            "range": "± 0.07143754328089812"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Enum)",
            "value": 35.64615789055824,
            "unit": "ns",
            "range": "± 0.10804397056284941"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: ListInt32)",
            "value": 37.79631555080414,
            "unit": "ns",
            "range": "± 1.0989935045175654"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: ListInt32)",
            "value": 252.52200063069662,
            "unit": "ns",
            "range": "± 2.1824493456011744"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: ListInt32)",
            "value": 32.290911853313446,
            "unit": "ns",
            "range": "± 0.9006922389792669"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: ListInt32)",
            "value": 322.0563790003459,
            "unit": "ns",
            "range": "± 16.169676392051688"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Dto)",
            "value": 25.78423422574997,
            "unit": "ns",
            "range": "± 0.05541398663858242"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Dto)",
            "value": 177.83368508021036,
            "unit": "ns",
            "range": "± 0.7262716367578016"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Dto)",
            "value": 32.9800160129865,
            "unit": "ns",
            "range": "± 0.45626675734717353"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Dto)",
            "value": 200.84405835469565,
            "unit": "ns",
            "range": "± 1.0163037357643294"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: AnonymousDto)",
            "value": 26.71851368745168,
            "unit": "ns",
            "range": "± 0.7706872025953198"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: AnonymousDto)",
            "value": 412.02556800842285,
            "unit": "ns",
            "range": "± 5.751323948930957"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: AnonymousDto)",
            "value": 40.815545241038,
            "unit": "ns",
            "range": "± 0.332010258575847"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: AnonymousDto)",
            "value": 355.1800274848938,
            "unit": "ns",
            "range": "± 10.035317817004916"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: WholeEvent)",
            "value": 29.468078414599102,
            "unit": "ns",
            "range": "± 0.07850139267985468"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: WholeEvent)",
            "value": 233.82282741864523,
            "unit": "ns",
            "range": "± 1.1728966691654412"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: WholeEvent)",
            "value": 25.106397931774456,
            "unit": "ns",
            "range": "± 0.13207799881512566"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: WholeEvent)",
            "value": 273.85595480600995,
            "unit": "ns",
            "range": "± 15.696371122366116"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 100, DuplicateLiterals: False)",
            "value": 146230.09187825522,
            "unit": "ns",
            "range": "± 4632.344096234205"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 100, DuplicateLiterals: True)",
            "value": 147399.94108072916,
            "unit": "ns",
            "range": "± 5830.884318157142"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 1000, DuplicateLiterals: False)",
            "value": 1518525.2740885417,
            "unit": "ns",
            "range": "± 73279.12225253525"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 1000, DuplicateLiterals: True)",
            "value": 1449940.2447916667,
            "unit": "ns",
            "range": "± 15118.035561948507"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 5000, DuplicateLiterals: False)",
            "value": 7555945.174479167,
            "unit": "ns",
            "range": "± 110275.99697458938"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 5000, DuplicateLiterals: True)",
            "value": 7225400.291666667,
            "unit": "ns",
            "range": "± 31736.155990913743"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 100)",
            "value": 4699997.184895833,
            "unit": "ns",
            "range": "± 779263.294205924"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 1000)",
            "value": 64004172.133333325,
            "unit": "ns",
            "range": "± 16520602.19353698"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 10000)",
            "value": 888409040.6666666,
            "unit": "ns",
            "range": "± 13732780.833122669"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 10)",
            "value": 360943.7906901042,
            "unit": "ns",
            "range": "± 4893.362731782604"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 100)",
            "value": 1688874.4986979167,
            "unit": "ns",
            "range": "± 9982.63655423196"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 500)",
            "value": 7205098.8515625,
            "unit": "ns",
            "range": "± 282118.85854123364"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.OneProperty",
            "value": 8.25187418361505,
            "unit": "ns",
            "range": "± 0.09722406324364997"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.FiveProperties",
            "value": 25.553612584869068,
            "unit": "ns",
            "range": "± 2.016640316268582"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.TwentyProperties",
            "value": 89.26798780759175,
            "unit": "ns",
            "range": "± 1.1297712307555747"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.GetSettings(Iterations: 1000)",
            "value": 151480.95251464844,
            "unit": "ns",
            "range": "± 605.4114621227554"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.SetSettings(Iterations: 1000)",
            "value": 224584.34741210938,
            "unit": "ns",
            "range": "± 840.142584215419"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.GetSettings(Iterations: 100000)",
            "value": 15497549.822916666,
            "unit": "ns",
            "range": "± 59515.4596449719"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.SetSettings(Iterations: 100000)",
            "value": 22994640.302083332,
            "unit": "ns",
            "range": "± 52883.6616387575"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.InstallMaterializeAvalonia(Nodes: 100)",
            "value": 1179374.4296875,
            "unit": "ns",
            "range": "± 74143.63131373977"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.RepeatedStateOnlyRendererUpdate(Nodes: 100)",
            "value": 134416.2049153646,
            "unit": "ns",
            "range": "± 3373.9271293439033"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.NativeTextInputRoundtrip(Nodes: 100)",
            "value": 231969.91243489584,
            "unit": "ns",
            "range": "± 6776.068180804966"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.KeyedListUpdate(Nodes: 100)",
            "value": 306139.1083984375,
            "unit": "ns",
            "range": "± 8051.574795126105"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.InstallMaterializeAvalonia(Nodes: 1000)",
            "value": 5735269.463541667,
            "unit": "ns",
            "range": "± 283385.4604162201"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.RepeatedStateOnlyRendererUpdate(Nodes: 1000)",
            "value": 475358.423828125,
            "unit": "ns",
            "range": "± 41964.43500291276"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.NativeTextInputRoundtrip(Nodes: 1000)",
            "value": 379481.8177083333,
            "unit": "ns",
            "range": "± 17005.560470337416"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.KeyedListUpdate(Nodes: 1000)",
            "value": 410896.6048177083,
            "unit": "ns",
            "range": "± 20745.398759750344"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.Validate(Nodes: 100)",
            "value": 10854.503122965494,
            "unit": "ns",
            "range": "± 123.47731201203285"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.Import(Nodes: 100)",
            "value": 385854.9544270833,
            "unit": "ns",
            "range": "± 33934.52500902585"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.InstallMaterialize(Nodes: 100)",
            "value": 1045271.5084635416,
            "unit": "ns",
            "range": "± 87105.60660763444"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.LocalButton(Nodes: 100)",
            "value": 44145.45627848307,
            "unit": "ns",
            "range": "± 2102.3701811928936"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.RemoteButton(Nodes: 100)",
            "value": 33518.98701985677,
            "unit": "ns",
            "range": "± 980.6636752794864"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.TwoWayText(Nodes: 100)",
            "value": 31008.88178507487,
            "unit": "ns",
            "range": "± 2092.7925800865623"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.Batch100Slots(Nodes: 100)",
            "value": 33059.23633829752,
            "unit": "ns",
            "range": "± 345.65537709283757"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.RejectOverLimit(Nodes: 100)",
            "value": 1597.20703125,
            "unit": "ns",
            "range": "± 40.91795691399497"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.Validate(Nodes: 1000)",
            "value": 68588.74204508464,
            "unit": "ns",
            "range": "± 37.47015031617727"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.Import(Nodes: 1000)",
            "value": 2981247.53125,
            "unit": "ns",
            "range": "± 241350.21659304455"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.InstallMaterialize(Nodes: 1000)",
            "value": 10051827.661458334,
            "unit": "ns",
            "range": "± 1189316.8905853305"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.LocalButton(Nodes: 1000)",
            "value": 119428.43147786458,
            "unit": "ns",
            "range": "± 2978.5505288372706"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.RemoteButton(Nodes: 1000)",
            "value": 112878.98400878906,
            "unit": "ns",
            "range": "± 2792.545569611811"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.TwoWayText(Nodes: 1000)",
            "value": 123347.21443684895,
            "unit": "ns",
            "range": "± 5561.093022508558"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.Batch100Slots(Nodes: 1000)",
            "value": 111198.62443033855,
            "unit": "ns",
            "range": "± 2227.9720285192666"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.RejectOverLimit(Nodes: 1000)",
            "value": 1583.438087463379,
            "unit": "ns",
            "range": "± 5.538851254502312"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.InstallAttachDetach(Nodes: 10, Items: 100)",
            "value": 1780548.5807291667,
            "unit": "ns",
            "range": "± 128037.63338372616"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.DisconnectReconnect(Nodes: 10, Items: 100)",
            "value": 3041678.7591145835,
            "unit": "ns",
            "range": "± 984680.0967557454"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.LocalButton(Nodes: 10, Items: 100)",
            "value": 63697.7157796224,
            "unit": "ns",
            "range": "± 1329.1434186099445"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.StateOnlyRerender(Nodes: 10, Items: 100)",
            "value": 60405.04420979818,
            "unit": "ns",
            "range": "± 454.0230886445635"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.BrowserTextAdmission(Nodes: 10, Items: 100)",
            "value": 122925.95947265625,
            "unit": "ns",
            "range": "± 2535.017274892651"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.Batch100Slots(Nodes: 10, Items: 100)",
            "value": 52237.05731201172,
            "unit": "ns",
            "range": "± 274.2618371827728"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.KeyedReorder(Nodes: 10, Items: 100)",
            "value": 77750.78828938802,
            "unit": "ns",
            "range": "± 3180.291516250656"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.InstallAttachDetach(Nodes: 10, Items: 1000)",
            "value": 6928728.348958333,
            "unit": "ns",
            "range": "± 379350.55361008714"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.DisconnectReconnect(Nodes: 10, Items: 1000)",
            "value": 8461911.552083334,
            "unit": "ns",
            "range": "± 519275.81156132545"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.LocalButton(Nodes: 10, Items: 1000)",
            "value": 273417.96858723956,
            "unit": "ns",
            "range": "± 1531.5617564027211"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.StateOnlyRerender(Nodes: 10, Items: 1000)",
            "value": 366089.39436848956,
            "unit": "ns",
            "range": "± 442.08935185418477"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.BrowserTextAdmission(Nodes: 10, Items: 1000)",
            "value": 543937.3803710938,
            "unit": "ns",
            "range": "± 12369.484088670091"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.Batch100Slots(Nodes: 10, Items: 1000)",
            "value": 279895.2574869792,
            "unit": "ns",
            "range": "± 16286.693515328787"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.KeyedReorder(Nodes: 10, Items: 1000)",
            "value": 535529.5026041666,
            "unit": "ns",
            "range": "± 27097.893194318243"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.InstallAttachDetach(Nodes: 100, Items: 100)",
            "value": 3226287.9283854165,
            "unit": "ns",
            "range": "± 143915.77804290678"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.DisconnectReconnect(Nodes: 100, Items: 100)",
            "value": 6259947.244791667,
            "unit": "ns",
            "range": "± 547099.2645092092"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.LocalButton(Nodes: 100, Items: 100)",
            "value": 67666.72721354167,
            "unit": "ns",
            "range": "± 2362.6421018457645"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.StateOnlyRerender(Nodes: 100, Items: 100)",
            "value": 100446.1319173177,
            "unit": "ns",
            "range": "± 604.7626516164022"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.BrowserTextAdmission(Nodes: 100, Items: 100)",
            "value": 189270.1326497396,
            "unit": "ns",
            "range": "± 4033.82836317589"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.Batch100Slots(Nodes: 100, Items: 100)",
            "value": 59808.7411702474,
            "unit": "ns",
            "range": "± 1114.5515911882185"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.KeyedReorder(Nodes: 100, Items: 100)",
            "value": 103953.6192220052,
            "unit": "ns",
            "range": "± 976.6520542389817"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.InstallAttachDetach(Nodes: 100, Items: 1000)",
            "value": 5985321.002604167,
            "unit": "ns",
            "range": "± 458900.79609219293"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.DisconnectReconnect(Nodes: 100, Items: 1000)",
            "value": 5798235.177083333,
            "unit": "ns",
            "range": "± 143700.50713065016"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.LocalButton(Nodes: 100, Items: 1000)",
            "value": 276631.53564453125,
            "unit": "ns",
            "range": "± 2047.1871754801666"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.StateOnlyRerender(Nodes: 100, Items: 1000)",
            "value": 425871.59879557294,
            "unit": "ns",
            "range": "± 14664.381877169772"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.BrowserTextAdmission(Nodes: 100, Items: 1000)",
            "value": 665480.7721354166,
            "unit": "ns",
            "range": "± 48627.449134521856"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.Batch100Slots(Nodes: 100, Items: 1000)",
            "value": 258682.65576171875,
            "unit": "ns",
            "range": "± 4933.197387445665"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.KeyedReorder(Nodes: 100, Items: 1000)",
            "value": 556726.4874674479,
            "unit": "ns",
            "range": "± 3653.3049590325577"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.InstallAttachDetach(Nodes: 1000, Items: 100)",
            "value": 5475906.208333333,
            "unit": "ns",
            "range": "± 152947.69239173125"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.DisconnectReconnect(Nodes: 1000, Items: 100)",
            "value": 8446037.71875,
            "unit": "ns",
            "range": "± 246669.87185032154"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.LocalButton(Nodes: 1000, Items: 100)",
            "value": 134086.9158528646,
            "unit": "ns",
            "range": "± 1882.3825088929996"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.StateOnlyRerender(Nodes: 1000, Items: 100)",
            "value": 907200.4685872396,
            "unit": "ns",
            "range": "± 2694.250913519727"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.BrowserTextAdmission(Nodes: 1000, Items: 100)",
            "value": 1587895.0768229167,
            "unit": "ns",
            "range": "± 12614.319982789171"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.Batch100Slots(Nodes: 1000, Items: 100)",
            "value": 122418.35493977864,
            "unit": "ns",
            "range": "± 713.5458338518255"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.KeyedReorder(Nodes: 1000, Items: 100)",
            "value": 721429.6642252604,
            "unit": "ns",
            "range": "± 821.6301004998301"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.InstallAttachDetach(Nodes: 1000, Items: 1000)",
            "value": 6361037.755208333,
            "unit": "ns",
            "range": "± 347738.76124504"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.DisconnectReconnect(Nodes: 1000, Items: 1000)",
            "value": 10504904.265625,
            "unit": "ns",
            "range": "± 479154.0433342591"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.LocalButton(Nodes: 1000, Items: 1000)",
            "value": 331365.30224609375,
            "unit": "ns",
            "range": "± 1181.322118338549"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.StateOnlyRerender(Nodes: 1000, Items: 1000)",
            "value": 1241951.2890625,
            "unit": "ns",
            "range": "± 11309.24911151728"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.BrowserTextAdmission(Nodes: 1000, Items: 1000)",
            "value": 2266626.2994791665,
            "unit": "ns",
            "range": "± 56423.05825309725"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.Batch100Slots(Nodes: 1000, Items: 1000)",
            "value": 311680.67757161456,
            "unit": "ns",
            "range": "± 200.91394831052463"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.KeyedReorder(Nodes: 1000, Items: 1000)",
            "value": 1152253.0852864583,
            "unit": "ns",
            "range": "± 2662.8802284156327"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiGridBenchmarks.UpdateSparseGridRow(Nodes: 100)",
            "value": 113530.80680338542,
            "unit": "ns",
            "range": "± 3811.274444950225"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiGridBenchmarks.UpdateSparseGridRow(Nodes: 1000)",
            "value": 388900.6796875,
            "unit": "ns",
            "range": "± 12959.766341814133"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 100)",
            "value": 72221.11197916667,
            "unit": "ns",
            "range": "± 2703.130589062864"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 1000)",
            "value": 714029.1455078125,
            "unit": "ns",
            "range": "± 10607.446057387153"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 10000)",
            "value": 7610646.6953125,
            "unit": "ns",
            "range": "± 239806.10176209718"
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
        "date": 1796054260019,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 1)",
            "value": 24439.584350585938,
            "unit": "ns",
            "range": "± 348.2673531117852"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 10)",
            "value": 69712.66666666667,
            "unit": "ns",
            "range": "± 9376.53251729875"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 100)",
            "value": 460382.6458333333,
            "unit": "ns",
            "range": "± 76444.49147622356"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 100)",
            "value": 2939.047898610433,
            "unit": "ns",
            "range": "± 14.33361498464302"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 100)",
            "value": 4432,
            "unit": "ns",
            "range": "± 1509.7446804012923"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 1000)",
            "value": 36686.92765299479,
            "unit": "ns",
            "range": "± 117.93793598651804"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 1000)",
            "value": 5047.166666666667,
            "unit": "ns",
            "range": "± 849.5271233653068"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 10000)",
            "value": 602631.7291666666,
            "unit": "ns",
            "range": "± 967.3590525551392"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 10000)",
            "value": 6870.333333333333,
            "unit": "ns",
            "range": "± 460.2285664029704"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 1)",
            "value": 99303.33333333333,
            "unit": "ns",
            "range": "± 18179.44535274202"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 10)",
            "value": 150730.33333333334,
            "unit": "ns",
            "range": "± 12247.360790526804"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 1000)",
            "value": 8581253.833333334,
            "unit": "ns",
            "range": "± 122527.8366671563"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 1)",
            "value": 81197.83333333333,
            "unit": "ns",
            "range": "± 21847.288260407364"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 10)",
            "value": 157160.16666666666,
            "unit": "ns",
            "range": "± 30788.372956902633"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 1000)",
            "value": 9291900.333333334,
            "unit": "ns",
            "range": "± 75558.32707473963"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 1)",
            "value": 71062.33333333333,
            "unit": "ns",
            "range": "± 11012.35371450324"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 10)",
            "value": 159486.33333333334,
            "unit": "ns",
            "range": "± 12203.07028306128"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 1000)",
            "value": 9882220,
            "unit": "ns",
            "range": "± 97966.10551103887"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 1)",
            "value": 101268.83333333333,
            "unit": "ns",
            "range": "± 12308.517958443792"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 10)",
            "value": 796149.8333333334,
            "unit": "ns",
            "range": "± 27525.148507016875"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 1000)",
            "value": 51059350.5,
            "unit": "ns",
            "range": "± 278863.4134536117"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Interpreter.InterpreterExpressionBenchmarks.ExecuteArithmeticLoopAsync(Iterations: 100)",
            "value": 18083.66028849284,
            "unit": "ns",
            "range": "± 18.04035101941621"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Interpreter.InterpreterExpressionBenchmarks.ExecuteArithmeticLoopAsync(Iterations: 10000)",
            "value": 48315.24281819662,
            "unit": "ns",
            "range": "± 138.75151056029532"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: False)",
            "value": 10154.618286132812,
            "unit": "ns",
            "range": "± 1273.4806689538939"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: False)",
            "value": 10573.079732259115,
            "unit": "ns",
            "range": "± 177.2291385817632"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: True)",
            "value": 10698.351786295572,
            "unit": "ns",
            "range": "± 274.90434235486487"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: True)",
            "value": 8673.144673665365,
            "unit": "ns",
            "range": "± 1943.504235636218"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: False)",
            "value": 31941.697224934895,
            "unit": "ns",
            "range": "± 655.5224445600178"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: False)",
            "value": 32788.63517252604,
            "unit": "ns",
            "range": "± 1739.9981079940399"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: True)",
            "value": 27587.812052408855,
            "unit": "ns",
            "range": "± 939.4351077405754"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: True)",
            "value": 29439.671875,
            "unit": "ns",
            "range": "± 1718.6920884770047"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.MessagePackPayloadBenchmarks.SerializeStructPayload",
            "value": 27.617642800013225,
            "unit": "ns",
            "range": "± 0.12186037650558013"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.MessagePackPayloadBenchmarks.DeserializeStructPayload",
            "value": 40.2567680478096,
            "unit": "ns",
            "range": "± 0.28495798158201546"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Int32)",
            "value": 6.478422522544861,
            "unit": "ns",
            "range": "± 0.039782028558019385"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Int32)",
            "value": 43.16989040374756,
            "unit": "ns",
            "range": "± 0.1339856949878638"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Int32)",
            "value": 19.432097136974335,
            "unit": "ns",
            "range": "± 0.06638751513072985"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Int32)",
            "value": 48.529871463775635,
            "unit": "ns",
            "range": "± 0.10388713065375606"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: String)",
            "value": 16.872489949067432,
            "unit": "ns",
            "range": "± 0.011523551354746567"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: String)",
            "value": 80.6852044860522,
            "unit": "ns",
            "range": "± 0.2872039802349758"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: String)",
            "value": 37.13421152035395,
            "unit": "ns",
            "range": "± 0.22247704467114018"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: String)",
            "value": 100.3460475007693,
            "unit": "ns",
            "range": "± 0.6274544119197972"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Enum)",
            "value": 6.483234157164891,
            "unit": "ns",
            "range": "± 0.06567662092412034"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Enum)",
            "value": 40.15715332825979,
            "unit": "ns",
            "range": "± 0.3833657587697527"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Enum)",
            "value": 17.184750656286877,
            "unit": "ns",
            "range": "± 0.09102327285060823"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Enum)",
            "value": 52.80336880683899,
            "unit": "ns",
            "range": "± 0.04602782647610236"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: ListInt32)",
            "value": 49.76358391841253,
            "unit": "ns",
            "range": "± 0.02409705472424379"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: ListInt32)",
            "value": 349.8352813720703,
            "unit": "ns",
            "range": "± 0.47452226212484655"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: ListInt32)",
            "value": 42.88970039288203,
            "unit": "ns",
            "range": "± 0.28044958244170065"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: ListInt32)",
            "value": 401.499085744222,
            "unit": "ns",
            "range": "± 1.2321239636712285"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Dto)",
            "value": 32.784754733244576,
            "unit": "ns",
            "range": "± 0.20553587326229142"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Dto)",
            "value": 232.5098046461741,
            "unit": "ns",
            "range": "± 0.41142969569445353"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Dto)",
            "value": 46.05657116572062,
            "unit": "ns",
            "range": "± 0.2164539740817968"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Dto)",
            "value": 266.223740418752,
            "unit": "ns",
            "range": "± 2.590298837486325"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: AnonymousDto)",
            "value": 33.06177033980688,
            "unit": "ns",
            "range": "± 0.2987360810104988"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: AnonymousDto)",
            "value": 556.689440091451,
            "unit": "ns",
            "range": "± 2.1659067819209947"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: AnonymousDto)",
            "value": 56.30021013816198,
            "unit": "ns",
            "range": "± 0.09587497532156868"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: AnonymousDto)",
            "value": 461.9264144897461,
            "unit": "ns",
            "range": "± 1.8940572310544823"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: WholeEvent)",
            "value": 36.180378913879395,
            "unit": "ns",
            "range": "± 0.039566593957738615"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: WholeEvent)",
            "value": 320.3264009157817,
            "unit": "ns",
            "range": "± 3.225932970708585"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: WholeEvent)",
            "value": 32.219533224900566,
            "unit": "ns",
            "range": "± 0.0652812156501678"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: WholeEvent)",
            "value": 354.0688600540161,
            "unit": "ns",
            "range": "± 0.5966302270443729"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 100, DuplicateLiterals: False)",
            "value": 176462.74861653647,
            "unit": "ns",
            "range": "± 697.047602931794"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 100, DuplicateLiterals: True)",
            "value": 176211.6603190104,
            "unit": "ns",
            "range": "± 672.0865379378054"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 1000, DuplicateLiterals: False)",
            "value": 1848263.2447916667,
            "unit": "ns",
            "range": "± 21844.49135689311"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 1000, DuplicateLiterals: True)",
            "value": 1856318.0638020833,
            "unit": "ns",
            "range": "± 40487.7025476443"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 5000, DuplicateLiterals: False)",
            "value": 9479141.265625,
            "unit": "ns",
            "range": "± 48057.855712003446"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 5000, DuplicateLiterals: True)",
            "value": 9111258.078125,
            "unit": "ns",
            "range": "± 62175.8776575535"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 100)",
            "value": 6498826.3828125,
            "unit": "ns",
            "range": "± 695961.4931321974"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 1000)",
            "value": 75463327.5,
            "unit": "ns",
            "range": "± 15802646.341235405"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 10000)",
            "value": 1175074129,
            "unit": "ns",
            "range": "± 14105985.401289908"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 10)",
            "value": 511130.4680989583,
            "unit": "ns",
            "range": "± 20742.408986089464"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 100)",
            "value": 2388365.3541666665,
            "unit": "ns",
            "range": "± 6354.48528494219"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 500)",
            "value": 9932177.088541666,
            "unit": "ns",
            "range": "± 4442.498309819307"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.OneProperty",
            "value": 11.751455823580423,
            "unit": "ns",
            "range": "± 0.3826020626681496"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.FiveProperties",
            "value": 33.63177637259165,
            "unit": "ns",
            "range": "± 0.23496501544040022"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.TwentyProperties",
            "value": 117.50437084833781,
            "unit": "ns",
            "range": "± 1.2671826773433823"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.GetSettings(Iterations: 1000)",
            "value": 225603.13240559897,
            "unit": "ns",
            "range": "± 411.7591139883536"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.SetSettings(Iterations: 1000)",
            "value": 327801.6279296875,
            "unit": "ns",
            "range": "± 881.7605544490951"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.GetSettings(Iterations: 100000)",
            "value": 22515296.208333332,
            "unit": "ns",
            "range": "± 140249.00900633878"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.SetSettings(Iterations: 100000)",
            "value": 32787792.583333332,
            "unit": "ns",
            "range": "± 11299.278217810623"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.InstallMaterializeAvalonia(Nodes: 100)",
            "value": 2755064.4322916665,
            "unit": "ns",
            "range": "± 449790.12700694555"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.RepeatedStateOnlyRendererUpdate(Nodes: 100)",
            "value": 221000.35807291666,
            "unit": "ns",
            "range": "± 15439.95370870595"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.NativeTextInputRoundtrip(Nodes: 100)",
            "value": 242905.7509765625,
            "unit": "ns",
            "range": "± 9000.972187434783"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.KeyedListUpdate(Nodes: 100)",
            "value": 394247.9993489583,
            "unit": "ns",
            "range": "± 34886.55672577273"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.InstallMaterializeAvalonia(Nodes: 1000)",
            "value": 7326845.135416667,
            "unit": "ns",
            "range": "± 271767.2619319504"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.RepeatedStateOnlyRendererUpdate(Nodes: 1000)",
            "value": 611071.0455729166,
            "unit": "ns",
            "range": "± 24400.039911581553"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.NativeTextInputRoundtrip(Nodes: 1000)",
            "value": 658214.6901041666,
            "unit": "ns",
            "range": "± 51194.07736218813"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.KeyedListUpdate(Nodes: 1000)",
            "value": 595730.32421875,
            "unit": "ns",
            "range": "± 24537.33516507611"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.Validate(Nodes: 100)",
            "value": 14839.041239420572,
            "unit": "ns",
            "range": "± 68.42445788506181"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.Import(Nodes: 100)",
            "value": 632966.9388020834,
            "unit": "ns",
            "range": "± 64763.71036953452"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.InstallMaterialize(Nodes: 100)",
            "value": 2356617.2005208335,
            "unit": "ns",
            "range": "± 679766.3130280741"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.LocalButton(Nodes: 100)",
            "value": 57439.720235188805,
            "unit": "ns",
            "range": "± 27.21770207763904"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.RemoteButton(Nodes: 100)",
            "value": 43621.52474975586,
            "unit": "ns",
            "range": "± 33.084195270628456"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.TwoWayText(Nodes: 100)",
            "value": 41139.728006998695,
            "unit": "ns",
            "range": "± 85.80401813607418"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.Batch100Slots(Nodes: 100)",
            "value": 46480.716664632164,
            "unit": "ns",
            "range": "± 94.67952594152578"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.RejectOverLimit(Nodes: 100)",
            "value": 2221.7236544291177,
            "unit": "ns",
            "range": "± 34.41823535229519"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.Validate(Nodes: 1000)",
            "value": 108265.95145670573,
            "unit": "ns",
            "range": "± 556.914308582975"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.Import(Nodes: 1000)",
            "value": 3624114.3020833335,
            "unit": "ns",
            "range": "± 154380.79224321007"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.InstallMaterialize(Nodes: 1000)",
            "value": 8857942.697916666,
            "unit": "ns",
            "range": "± 1719418.0317850611"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.LocalButton(Nodes: 1000)",
            "value": 166602.26953125,
            "unit": "ns",
            "range": "± 1101.7318770864827"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.RemoteButton(Nodes: 1000)",
            "value": 143814.14021809897,
            "unit": "ns",
            "range": "± 470.8276236683607"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.TwoWayText(Nodes: 1000)",
            "value": 149043.58374023438,
            "unit": "ns",
            "range": "± 506.8651344826189"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.Batch100Slots(Nodes: 1000)",
            "value": 151196.89510091147,
            "unit": "ns",
            "range": "± 599.6569381011615"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.RejectOverLimit(Nodes: 1000)",
            "value": 2221.955576578776,
            "unit": "ns",
            "range": "± 45.21040048095862"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.InstallAttachDetach(Nodes: 10, Items: 100)",
            "value": 3108727.5442708335,
            "unit": "ns",
            "range": "± 107743.25924933575"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.DisconnectReconnect(Nodes: 10, Items: 100)",
            "value": 5895782.947916667,
            "unit": "ns",
            "range": "± 153898.96032808034"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.LocalButton(Nodes: 10, Items: 100)",
            "value": 83803.29866536458,
            "unit": "ns",
            "range": "± 399.51158397740977"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.StateOnlyRerender(Nodes: 10, Items: 100)",
            "value": 81591.7823079427,
            "unit": "ns",
            "range": "± 194.464437677697"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.BrowserTextAdmission(Nodes: 10, Items: 100)",
            "value": 165597.0625,
            "unit": "ns",
            "range": "± 9851.4207563793"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.Batch100Slots(Nodes: 10, Items: 100)",
            "value": 69914.83374023438,
            "unit": "ns",
            "range": "± 71.86552093309804"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.KeyedReorder(Nodes: 10, Items: 100)",
            "value": 98006.28365071614,
            "unit": "ns",
            "range": "± 258.19190198224715"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.InstallAttachDetach(Nodes: 10, Items: 1000)",
            "value": 4575742.708333333,
            "unit": "ns",
            "range": "± 48936.48365961092"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.DisconnectReconnect(Nodes: 10, Items: 1000)",
            "value": 5561695.390625,
            "unit": "ns",
            "range": "± 100513.91559216537"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.LocalButton(Nodes: 10, Items: 1000)",
            "value": 376382.9983723958,
            "unit": "ns",
            "range": "± 3197.077923876029"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.StateOnlyRerender(Nodes: 10, Items: 1000)",
            "value": 496623.5611979167,
            "unit": "ns",
            "range": "± 601.3018016875213"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.BrowserTextAdmission(Nodes: 10, Items: 1000)",
            "value": 713203.2493489584,
            "unit": "ns",
            "range": "± 4122.697034561785"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.Batch100Slots(Nodes: 10, Items: 1000)",
            "value": 365577.9563802083,
            "unit": "ns",
            "range": "± 660.7985542361237"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.KeyedReorder(Nodes: 10, Items: 1000)",
            "value": 672263.3063151041,
            "unit": "ns",
            "range": "± 156.09172533750473"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.InstallAttachDetach(Nodes: 100, Items: 100)",
            "value": 3884726.6744791665,
            "unit": "ns",
            "range": "± 716130.3988670766"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.DisconnectReconnect(Nodes: 100, Items: 100)",
            "value": 6462600.296875,
            "unit": "ns",
            "range": "± 1347561.3661623227"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.LocalButton(Nodes: 100, Items: 100)",
            "value": 93476.48844401042,
            "unit": "ns",
            "range": "± 221.18957628143514"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.StateOnlyRerender(Nodes: 100, Items: 100)",
            "value": 135546.59659830728,
            "unit": "ns",
            "range": "± 88.03818330972616"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.BrowserTextAdmission(Nodes: 100, Items: 100)",
            "value": 262736.5345052083,
            "unit": "ns",
            "range": "± 11744.185331458986"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.Batch100Slots(Nodes: 100, Items: 100)",
            "value": 80705.27392578125,
            "unit": "ns",
            "range": "± 49.13692548938664"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.KeyedReorder(Nodes: 100, Items: 100)",
            "value": 142177.1326497396,
            "unit": "ns",
            "range": "± 347.7241462722077"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.InstallAttachDetach(Nodes: 100, Items: 1000)",
            "value": 5521320.291666667,
            "unit": "ns",
            "range": "± 1736631.9523966305"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.DisconnectReconnect(Nodes: 100, Items: 1000)",
            "value": 6620309.197916667,
            "unit": "ns",
            "range": "± 123051.35286133675"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.LocalButton(Nodes: 100, Items: 1000)",
            "value": 393203.24918619794,
            "unit": "ns",
            "range": "± 989.2737509241241"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.StateOnlyRerender(Nodes: 100, Items: 1000)",
            "value": 578986.5177408854,
            "unit": "ns",
            "range": "± 1950.4255012063024"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.BrowserTextAdmission(Nodes: 100, Items: 1000)",
            "value": 827822.9622395834,
            "unit": "ns",
            "range": "± 11603.998950244853"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.Batch100Slots(Nodes: 100, Items: 1000)",
            "value": 370507.2268880208,
            "unit": "ns",
            "range": "± 1305.4798541559433"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.KeyedReorder(Nodes: 100, Items: 1000)",
            "value": 749546.0794270834,
            "unit": "ns",
            "range": "± 8081.371457725564"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.InstallAttachDetach(Nodes: 1000, Items: 100)",
            "value": 6963914.364583333,
            "unit": "ns",
            "range": "± 395477.12862671266"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.DisconnectReconnect(Nodes: 1000, Items: 100)",
            "value": 10413417.59375,
            "unit": "ns",
            "range": "± 51052.07900179978"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.LocalButton(Nodes: 1000, Items: 100)",
            "value": 200388.75748697916,
            "unit": "ns",
            "range": "± 536.087776350615"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.StateOnlyRerender(Nodes: 1000, Items: 100)",
            "value": 1285914.2115885417,
            "unit": "ns",
            "range": "± 4722.816602360494"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.BrowserTextAdmission(Nodes: 1000, Items: 100)",
            "value": 2195796.0963541665,
            "unit": "ns",
            "range": "± 9393.844844084464"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.Batch100Slots(Nodes: 1000, Items: 100)",
            "value": 188013.48266601562,
            "unit": "ns",
            "range": "± 494.8005085848242"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.KeyedReorder(Nodes: 1000, Items: 100)",
            "value": 1022358.373046875,
            "unit": "ns",
            "range": "± 2959.8259075621613"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.InstallAttachDetach(Nodes: 1000, Items: 1000)",
            "value": 7983319.0625,
            "unit": "ns",
            "range": "± 294977.66708190675"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.DisconnectReconnect(Nodes: 1000, Items: 1000)",
            "value": 13307939.052083334,
            "unit": "ns",
            "range": "± 18541.96956951788"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.LocalButton(Nodes: 1000, Items: 1000)",
            "value": 517325.2145182292,
            "unit": "ns",
            "range": "± 18288.933458581527"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.StateOnlyRerender(Nodes: 1000, Items: 1000)",
            "value": 1768440.0162760417,
            "unit": "ns",
            "range": "± 20113.256041923698"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.BrowserTextAdmission(Nodes: 1000, Items: 1000)",
            "value": 2835424.49609375,
            "unit": "ns",
            "range": "± 14328.320217610195"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.Batch100Slots(Nodes: 1000, Items: 1000)",
            "value": 471927.17789713544,
            "unit": "ns",
            "range": "± 129.7742895113263"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.KeyedReorder(Nodes: 1000, Items: 1000)",
            "value": 1676960.3619791667,
            "unit": "ns",
            "range": "± 4371.816834643697"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiGridBenchmarks.UpdateSparseGridRow(Nodes: 100)",
            "value": 205372.87955729166,
            "unit": "ns",
            "range": "± 29335.030728517653"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiGridBenchmarks.UpdateSparseGridRow(Nodes: 1000)",
            "value": 518627.3977864583,
            "unit": "ns",
            "range": "± 9019.264086308296"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 100)",
            "value": 103803.39766438802,
            "unit": "ns",
            "range": "± 422.6849719568951"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 1000)",
            "value": 1010620.1002604166,
            "unit": "ns",
            "range": "± 26156.486104185995"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 10000)",
            "value": 10270237.479166666,
            "unit": "ns",
            "range": "± 280355.30471139814"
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
        "date": 1796658815465,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 1)",
            "value": 18564.652079264324,
            "unit": "ns",
            "range": "± 183.60584883823034"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 10)",
            "value": 38656.93994140625,
            "unit": "ns",
            "range": "± 441.23777539843525"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 100)",
            "value": 241291.38997395834,
            "unit": "ns",
            "range": "± 6342.974479921449"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 100)",
            "value": 2348.436679840088,
            "unit": "ns",
            "range": "± 0.3914428149527023"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 100)",
            "value": 2177.8333333333335,
            "unit": "ns",
            "range": "± 1289.6357366843295"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 1000)",
            "value": 26996.278411865234,
            "unit": "ns",
            "range": "± 392.2006862261303"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 1000)",
            "value": 3785.3333333333335,
            "unit": "ns",
            "range": "± 2167.696550104127"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 10000)",
            "value": 459675.83251953125,
            "unit": "ns",
            "range": "± 5165.435193072656"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 10000)",
            "value": 4270.5,
            "unit": "ns",
            "range": "± 472.95560045315034"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 1)",
            "value": 51710,
            "unit": "ns",
            "range": "± 17380.421053587856"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 10)",
            "value": 107861.33333333333,
            "unit": "ns",
            "range": "± 21274.949643497006"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 1000)",
            "value": 6812973.166666667,
            "unit": "ns",
            "range": "± 128055.63773740434"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 1)",
            "value": 54116.333333333336,
            "unit": "ns",
            "range": "± 27032.129777975933"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 10)",
            "value": 119633.33333333333,
            "unit": "ns",
            "range": "± 13658.487922655762"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 1000)",
            "value": 7312387.166666667,
            "unit": "ns",
            "range": "± 9558.472280303653"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 1)",
            "value": 60298.833333333336,
            "unit": "ns",
            "range": "± 22252.38599191856"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 10)",
            "value": 127217.33333333333,
            "unit": "ns",
            "range": "± 11313.932045638834"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 1000)",
            "value": 7700601.166666667,
            "unit": "ns",
            "range": "± 86519.5041613932"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 1)",
            "value": 80567.83333333333,
            "unit": "ns",
            "range": "± 10803.808695702333"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 10)",
            "value": 572333.8333333334,
            "unit": "ns",
            "range": "± 30656.63608965167"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 1000)",
            "value": 42781556.333333336,
            "unit": "ns",
            "range": "± 151829.73785241588"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Interpreter.InterpreterExpressionBenchmarks.ExecuteArithmeticLoopAsync(Iterations: 100)",
            "value": 14341.177719116211,
            "unit": "ns",
            "range": "± 40.79203157176907"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Interpreter.InterpreterExpressionBenchmarks.ExecuteArithmeticLoopAsync(Iterations: 10000)",
            "value": 38377.537841796875,
            "unit": "ns",
            "range": "± 57.29693570922468"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: False)",
            "value": 10359.108154296875,
            "unit": "ns",
            "range": "± 2267.4557757349257"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: False)",
            "value": 7854.493199666341,
            "unit": "ns",
            "range": "± 254.642884184886"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: True)",
            "value": 5289.348124186198,
            "unit": "ns",
            "range": "± 180.80792495208317"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: True)",
            "value": 5348.610992431641,
            "unit": "ns",
            "range": "± 55.58634974258074"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: False)",
            "value": 23520.19431559245,
            "unit": "ns",
            "range": "± 216.62722368430022"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: False)",
            "value": 24171.58426920573,
            "unit": "ns",
            "range": "± 858.2328794378213"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: True)",
            "value": 20107.716044108074,
            "unit": "ns",
            "range": "± 525.9469880979708"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: True)",
            "value": 20378.298380533855,
            "unit": "ns",
            "range": "± 85.67177715747572"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.MessagePackPayloadBenchmarks.SerializeStructPayload",
            "value": 22.602014938990276,
            "unit": "ns",
            "range": "± 0.006586919995039424"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.MessagePackPayloadBenchmarks.DeserializeStructPayload",
            "value": 35.443343073129654,
            "unit": "ns",
            "range": "± 0.24201770103596865"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Int32)",
            "value": 5.528534971177578,
            "unit": "ns",
            "range": "± 0.012489251039598546"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Int32)",
            "value": 33.712597995996475,
            "unit": "ns",
            "range": "± 0.08581710338384446"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Int32)",
            "value": 13.815175890922546,
            "unit": "ns",
            "range": "± 0.02637211443491165"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Int32)",
            "value": 38.51137845714887,
            "unit": "ns",
            "range": "± 0.14337736353303804"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: String)",
            "value": 13.233824814359346,
            "unit": "ns",
            "range": "± 0.005606089473012094"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: String)",
            "value": 61.881317377090454,
            "unit": "ns",
            "range": "± 0.8802805329507662"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: String)",
            "value": 28.157677561044693,
            "unit": "ns",
            "range": "± 0.2550096823328074"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: String)",
            "value": 77.79780562718709,
            "unit": "ns",
            "range": "± 0.4962496393279406"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Enum)",
            "value": 5.562317572534084,
            "unit": "ns",
            "range": "± 0.013919371502882279"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Enum)",
            "value": 38.75869826475779,
            "unit": "ns",
            "range": "± 0.005234951005476566"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Enum)",
            "value": 13.994947681824366,
            "unit": "ns",
            "range": "± 0.13371825101830764"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Enum)",
            "value": 38.24675442775091,
            "unit": "ns",
            "range": "± 0.07151626765414426"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: ListInt32)",
            "value": 39.329461415608726,
            "unit": "ns",
            "range": "± 0.23491478870409255"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: ListInt32)",
            "value": 277.2815583546956,
            "unit": "ns",
            "range": "± 2.0673884700656435"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: ListInt32)",
            "value": 30.910536994536717,
            "unit": "ns",
            "range": "± 0.6850866606113244"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: ListInt32)",
            "value": 321.4172879854838,
            "unit": "ns",
            "range": "± 1.8430579099487239"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Dto)",
            "value": 25.915291160345078,
            "unit": "ns",
            "range": "± 0.03922399385536103"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Dto)",
            "value": 184.9281224409739,
            "unit": "ns",
            "range": "± 1.2939976846407564"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Dto)",
            "value": 33.423627396424614,
            "unit": "ns",
            "range": "± 0.6171701306591965"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Dto)",
            "value": 229.36688748995462,
            "unit": "ns",
            "range": "± 3.7277595170186872"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: AnonymousDto)",
            "value": 26.29051126043002,
            "unit": "ns",
            "range": "± 0.07665981088458795"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: AnonymousDto)",
            "value": 430.16966422398883,
            "unit": "ns",
            "range": "± 1.9020024206232384"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: AnonymousDto)",
            "value": 44.396178325017296,
            "unit": "ns",
            "range": "± 0.3369663926892012"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: AnonymousDto)",
            "value": 468.108913898468,
            "unit": "ns",
            "range": "± 0.31494813865947957"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: WholeEvent)",
            "value": 29.14913433790207,
            "unit": "ns",
            "range": "± 0.01867736475189437"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: WholeEvent)",
            "value": 242.6760571797689,
            "unit": "ns",
            "range": "± 0.11168091624109718"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: WholeEvent)",
            "value": 23.49851605296135,
            "unit": "ns",
            "range": "± 0.11335580449259298"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: WholeEvent)",
            "value": 268.37871249516803,
            "unit": "ns",
            "range": "± 0.7476970417416906"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 100, DuplicateLiterals: False)",
            "value": 133520.48600260416,
            "unit": "ns",
            "range": "± 345.68970399909296"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 100, DuplicateLiterals: True)",
            "value": 132645.7138671875,
            "unit": "ns",
            "range": "± 785.046345683148"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 1000, DuplicateLiterals: False)",
            "value": 1398695.12109375,
            "unit": "ns",
            "range": "± 17855.91402999117"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 1000, DuplicateLiterals: True)",
            "value": 1370929.2666015625,
            "unit": "ns",
            "range": "± 8094.311569774992"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 5000, DuplicateLiterals: False)",
            "value": 7233497.1484375,
            "unit": "ns",
            "range": "± 12397.774880361832"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 5000, DuplicateLiterals: True)",
            "value": 7091622.302083333,
            "unit": "ns",
            "range": "± 59329.62312981887"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 100)",
            "value": 5190260.286458333,
            "unit": "ns",
            "range": "± 1533130.1615340663"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 1000)",
            "value": 18906610.177083332,
            "unit": "ns",
            "range": "± 464064.72793254897"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 10000)",
            "value": 888634780.3333334,
            "unit": "ns",
            "range": "± 17077776.191663958"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 10)",
            "value": 380596.3359375,
            "unit": "ns",
            "range": "± 2017.4450407450688"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 100)",
            "value": 1845486.5247395833,
            "unit": "ns",
            "range": "± 5944.219990773486"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 500)",
            "value": 7295150.815104167,
            "unit": "ns",
            "range": "± 16088.190117041933"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.OneProperty",
            "value": 8.972129245599112,
            "unit": "ns",
            "range": "± 0.011054252597706727"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.FiveProperties",
            "value": 25.99874084194501,
            "unit": "ns",
            "range": "± 0.05270292107215042"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.TwentyProperties",
            "value": 85.62921816110611,
            "unit": "ns",
            "range": "± 0.09321542704389728"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.GetSettings(Iterations: 1000)",
            "value": 159649.955078125,
            "unit": "ns",
            "range": "± 279.8131314133768"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.SetSettings(Iterations: 1000)",
            "value": 235855.876953125,
            "unit": "ns",
            "range": "± 1891.7639111387768"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.GetSettings(Iterations: 100000)",
            "value": 15889367.177083334,
            "unit": "ns",
            "range": "± 57974.46446687566"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.SetSettings(Iterations: 100000)",
            "value": 23085621.916666668,
            "unit": "ns",
            "range": "± 26515.708512028425"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.InstallMaterializeAvalonia(Nodes: 100)",
            "value": 1040487.6809895834,
            "unit": "ns",
            "range": "± 66297.3857529107"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.RepeatedStateOnlyRendererUpdate(Nodes: 100)",
            "value": 107594.50602213542,
            "unit": "ns",
            "range": "± 5686.748340651105"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.NativeTextInputRoundtrip(Nodes: 100)",
            "value": 183968.546875,
            "unit": "ns",
            "range": "± 17759.35784083007"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.KeyedListUpdate(Nodes: 100)",
            "value": 233351.8447265625,
            "unit": "ns",
            "range": "± 10492.25136828521"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.InstallMaterializeAvalonia(Nodes: 1000)",
            "value": 5101474.421875,
            "unit": "ns",
            "range": "± 40652.80382992287"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.RepeatedStateOnlyRendererUpdate(Nodes: 1000)",
            "value": 441840.55859375,
            "unit": "ns",
            "range": "± 14381.180107044074"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.NativeTextInputRoundtrip(Nodes: 1000)",
            "value": 421598.2356770833,
            "unit": "ns",
            "range": "± 72773.1863862981"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.KeyedListUpdate(Nodes: 1000)",
            "value": 322798.263671875,
            "unit": "ns",
            "range": "± 46956.63026008563"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.Validate(Nodes: 100)",
            "value": 9497.748504638672,
            "unit": "ns",
            "range": "± 18.492510936872243"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.Import(Nodes: 100)",
            "value": 671915.4583333334,
            "unit": "ns",
            "range": "± 384649.26513333246"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.InstallMaterialize(Nodes: 100)",
            "value": 890709.6165364584,
            "unit": "ns",
            "range": "± 79824.56942363718"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.LocalButton(Nodes: 100)",
            "value": 42380.57067871094,
            "unit": "ns",
            "range": "± 59.04613510740429"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.RemoteButton(Nodes: 100)",
            "value": 30831.743052164715,
            "unit": "ns",
            "range": "± 23.00534294230197"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.TwoWayText(Nodes: 100)",
            "value": 29387.86592610677,
            "unit": "ns",
            "range": "± 41.289308817386484"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.Batch100Slots(Nodes: 100)",
            "value": 34882.82401529948,
            "unit": "ns",
            "range": "± 109.8568521567455"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.RejectOverLimit(Nodes: 100)",
            "value": 1663.38947614034,
            "unit": "ns",
            "range": "± 5.4777835746433166"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.Validate(Nodes: 1000)",
            "value": 66727.50154622395,
            "unit": "ns",
            "range": "± 68.74464354253575"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.Import(Nodes: 1000)",
            "value": 3248291.5833333335,
            "unit": "ns",
            "range": "± 382695.3578135003"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.InstallMaterialize(Nodes: 1000)",
            "value": 9908192.96875,
            "unit": "ns",
            "range": "± 1873582.6766002807"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.LocalButton(Nodes: 1000)",
            "value": 111231.38643391927,
            "unit": "ns",
            "range": "± 103.62942430443248"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.RemoteButton(Nodes: 1000)",
            "value": 96727.18127441406,
            "unit": "ns",
            "range": "± 339.64973658156975"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.TwoWayText(Nodes: 1000)",
            "value": 106080.81103515625,
            "unit": "ns",
            "range": "± 137.35422876372925"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.Batch100Slots(Nodes: 1000)",
            "value": 104923.52034505208,
            "unit": "ns",
            "range": "± 130.38444936002065"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.RejectOverLimit(Nodes: 1000)",
            "value": 1663.073247909546,
            "unit": "ns",
            "range": "± 0.9982822345551143"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.InstallAttachDetach(Nodes: 10, Items: 100)",
            "value": 1632600.0208333333,
            "unit": "ns",
            "range": "± 367907.27744918194"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.DisconnectReconnect(Nodes: 10, Items: 100)",
            "value": 3356469.6080729165,
            "unit": "ns",
            "range": "± 457323.12051277247"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.LocalButton(Nodes: 10, Items: 100)",
            "value": 60000.40372721354,
            "unit": "ns",
            "range": "± 74.4175528569633"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.StateOnlyRerender(Nodes: 10, Items: 100)",
            "value": 58733.92201741537,
            "unit": "ns",
            "range": "± 177.70083602273567"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.BrowserTextAdmission(Nodes: 10, Items: 100)",
            "value": 105786.42919921875,
            "unit": "ns",
            "range": "± 2661.3249269858143"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.Batch100Slots(Nodes: 10, Items: 100)",
            "value": 51059.072814941406,
            "unit": "ns",
            "range": "± 96.53364653028689"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.KeyedReorder(Nodes: 10, Items: 100)",
            "value": 72196.57230631511,
            "unit": "ns",
            "range": "± 308.333352896243"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.InstallAttachDetach(Nodes: 10, Items: 1000)",
            "value": 6634182.4140625,
            "unit": "ns",
            "range": "± 280130.41335704277"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.DisconnectReconnect(Nodes: 10, Items: 1000)",
            "value": 12992593.5,
            "unit": "ns",
            "range": "± 1148776.999285892"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.LocalButton(Nodes: 10, Items: 1000)",
            "value": 256242.6941731771,
            "unit": "ns",
            "range": "± 342.9010807459938"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.StateOnlyRerender(Nodes: 10, Items: 1000)",
            "value": 360356.296875,
            "unit": "ns",
            "range": "± 934.7616873399729"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.BrowserTextAdmission(Nodes: 10, Items: 1000)",
            "value": 501382.1318359375,
            "unit": "ns",
            "range": "± 3264.2374798612836"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.Batch100Slots(Nodes: 10, Items: 1000)",
            "value": 249195.75048828125,
            "unit": "ns",
            "range": "± 682.8233390658364"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.KeyedReorder(Nodes: 10, Items: 1000)",
            "value": 481241.7464192708,
            "unit": "ns",
            "range": "± 283.23549758122715"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.InstallAttachDetach(Nodes: 100, Items: 100)",
            "value": 3479434.1692708335,
            "unit": "ns",
            "range": "± 175442.59502261033"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.DisconnectReconnect(Nodes: 100, Items: 100)",
            "value": 6434625.359375,
            "unit": "ns",
            "range": "± 175195.41700022246"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.LocalButton(Nodes: 100, Items: 100)",
            "value": 66227.71293131511,
            "unit": "ns",
            "range": "± 39.82040087902322"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.StateOnlyRerender(Nodes: 100, Items: 100)",
            "value": 98809.77803548177,
            "unit": "ns",
            "range": "± 229.83977939349347"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.BrowserTextAdmission(Nodes: 100, Items: 100)",
            "value": 173155.40234375,
            "unit": "ns",
            "range": "± 3646.637505484468"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.Batch100Slots(Nodes: 100, Items: 100)",
            "value": 58321.92169189453,
            "unit": "ns",
            "range": "± 48.642368747028506"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.KeyedReorder(Nodes: 100, Items: 100)",
            "value": 102704.23921712239,
            "unit": "ns",
            "range": "± 86.63587732664823"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.InstallAttachDetach(Nodes: 100, Items: 1000)",
            "value": 5895457.682291667,
            "unit": "ns",
            "range": "± 2124677.7379198764"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.DisconnectReconnect(Nodes: 100, Items: 1000)",
            "value": 5047162,
            "unit": "ns",
            "range": "± 111016.48829365362"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.LocalButton(Nodes: 100, Items: 1000)",
            "value": 262884.9527994792,
            "unit": "ns",
            "range": "± 331.8928649639022"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.StateOnlyRerender(Nodes: 100, Items: 1000)",
            "value": 403730.69547526044,
            "unit": "ns",
            "range": "± 2683.185147518782"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.BrowserTextAdmission(Nodes: 100, Items: 1000)",
            "value": 590542.8528645834,
            "unit": "ns",
            "range": "± 5612.295612969775"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.Batch100Slots(Nodes: 100, Items: 1000)",
            "value": 261183.5341796875,
            "unit": "ns",
            "range": "± 1059.8437274102207"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.KeyedReorder(Nodes: 100, Items: 1000)",
            "value": 536459.5047200521,
            "unit": "ns",
            "range": "± 7175.451285995147"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.InstallAttachDetach(Nodes: 1000, Items: 100)",
            "value": 6363820.755208333,
            "unit": "ns",
            "range": "± 877644.2266005883"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.DisconnectReconnect(Nodes: 1000, Items: 100)",
            "value": 8072136.875,
            "unit": "ns",
            "range": "± 95578.77598331647"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.LocalButton(Nodes: 1000, Items: 100)",
            "value": 144201.56673177084,
            "unit": "ns",
            "range": "± 1026.2541964745226"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.StateOnlyRerender(Nodes: 1000, Items: 100)",
            "value": 987883.9388020834,
            "unit": "ns",
            "range": "± 5740.465039131187"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.BrowserTextAdmission(Nodes: 1000, Items: 100)",
            "value": 1707412.1653645833,
            "unit": "ns",
            "range": "± 27853.094880881363"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.Batch100Slots(Nodes: 1000, Items: 100)",
            "value": 133319.42708333334,
            "unit": "ns",
            "range": "± 411.6778698321094"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.KeyedReorder(Nodes: 1000, Items: 100)",
            "value": 754058.9576822916,
            "unit": "ns",
            "range": "± 865.3863613911558"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.InstallAttachDetach(Nodes: 1000, Items: 1000)",
            "value": 5985563.296875,
            "unit": "ns",
            "range": "± 235240.74231336048"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.DisconnectReconnect(Nodes: 1000, Items: 1000)",
            "value": 9988755.265625,
            "unit": "ns",
            "range": "± 35902.70220748796"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.LocalButton(Nodes: 1000, Items: 1000)",
            "value": 351300.708984375,
            "unit": "ns",
            "range": "± 76.99343599945506"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.StateOnlyRerender(Nodes: 1000, Items: 1000)",
            "value": 1300718.4140625,
            "unit": "ns",
            "range": "± 1528.995345372412"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.BrowserTextAdmission(Nodes: 1000, Items: 1000)",
            "value": 2213574.8151041665,
            "unit": "ns",
            "range": "± 11865.871253126948"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.Batch100Slots(Nodes: 1000, Items: 1000)",
            "value": 336977.9117838542,
            "unit": "ns",
            "range": "± 329.05167341194186"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.KeyedReorder(Nodes: 1000, Items: 1000)",
            "value": 1224132.052734375,
            "unit": "ns",
            "range": "± 1121.7741709520155"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiGridBenchmarks.UpdateSparseGridRow(Nodes: 100)",
            "value": 89418.109375,
            "unit": "ns",
            "range": "± 4423.322045062831"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiGridBenchmarks.UpdateSparseGridRow(Nodes: 1000)",
            "value": 371326.8323567708,
            "unit": "ns",
            "range": "± 6821.060370895639"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 100)",
            "value": 72523.29020182292,
            "unit": "ns",
            "range": "± 111.66272071303199"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 1000)",
            "value": 731746.5022786459,
            "unit": "ns",
            "range": "± 5955.616983880992"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 10000)",
            "value": 8230424.270833333,
            "unit": "ns",
            "range": "± 82544.5194346798"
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
        "date": 1797855411309,
        "tool": "benchmarkdotnet",
        "benches": [
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 1)",
            "value": 19948.66678873698,
            "unit": "ns",
            "range": "± 62.62275101739988"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 10)",
            "value": 41314.374186197914,
            "unit": "ns",
            "range": "± 289.8682796868368"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.BindingReferencePlanBenchmarks.PrepareSharedHelperGraph(EntrypointCount: 100)",
            "value": 253099.60774739584,
            "unit": "ns",
            "range": "± 2488.809553553588"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 100)",
            "value": 2372.1510378519692,
            "unit": "ns",
            "range": "± 9.079881687611222"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 100)",
            "value": 4376.166666666667,
            "unit": "ns",
            "range": "± 2771.932238229018"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 1000)",
            "value": 31292.7172648112,
            "unit": "ns",
            "range": "± 99.85165880591856"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 1000)",
            "value": 3453.6666666666665,
            "unit": "ns",
            "range": "± 1606.8491943344695"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.ValidateMapShape(EntryCount: 10000)",
            "value": 478113.6048177083,
            "unit": "ns",
            "range": "± 634.1050718057915"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Core.MapTraversalBenchmarks.MeterMapShape(EntryCount: 10000)",
            "value": 4087.8333333333335,
            "unit": "ns",
            "range": "± 720.566675147646"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 1)",
            "value": 72774.83333333333,
            "unit": "ns",
            "range": "± 3666.9880465217407"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 10)",
            "value": 125388,
            "unit": "ns",
            "range": "± 28287.165782382654"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 0, RequestCount: 1000)",
            "value": 7514009.166666667,
            "unit": "ns",
            "range": "± 759158.8147471736"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 1)",
            "value": 61918.5,
            "unit": "ns",
            "range": "± 21882.942969354008"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 10)",
            "value": 122869.5,
            "unit": "ns",
            "range": "± 7152.896825762273"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 32, RequestCount: 1000)",
            "value": 7639999.666666667,
            "unit": "ns",
            "range": "± 72400.39564348619"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 1)",
            "value": 61759.833333333336,
            "unit": "ns",
            "range": "± 22433.49786220003"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 10)",
            "value": 135359.83333333334,
            "unit": "ns",
            "range": "± 33750.99071632318"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 1024, RequestCount: 1000)",
            "value": 8142938,
            "unit": "ns",
            "range": "± 18610.751972985938"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 1)",
            "value": 88361.66666666667,
            "unit": "ns",
            "range": "± 14739.06378754544"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 10)",
            "value": 589005.1666666666,
            "unit": "ns",
            "range": "± 40245.05978792097"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Http.HttpGrantParsingBenchmarks.RepeatedHttpGets(ResponseBytes: 65536, RequestCount: 1000)",
            "value": 42729838.333333336,
            "unit": "ns",
            "range": "± 462422.5066076837"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Interpreter.InterpreterExpressionBenchmarks.ExecuteArithmeticLoopAsync(Iterations: 100)",
            "value": 14462.427210489908,
            "unit": "ns",
            "range": "± 19.700901664517932"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Interpreter.InterpreterExpressionBenchmarks.ExecuteArithmeticLoopAsync(Iterations: 10000)",
            "value": 39633.64196777344,
            "unit": "ns",
            "range": "± 115.34254638361175"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: False)",
            "value": 7661.891306559245,
            "unit": "ns",
            "range": "± 61.47555283337064"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: False)",
            "value": 7808.824320475261,
            "unit": "ns",
            "range": "± 286.25127170601564"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: True)",
            "value": 5304.816797892253,
            "unit": "ns",
            "range": "± 51.972255597065946"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.InMemoryRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: True)",
            "value": 5723.542907714844,
            "unit": "ns",
            "range": "± 113.41790355517729"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: False)",
            "value": 23307.318420410156,
            "unit": "ns",
            "range": "± 129.53547483755435"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: False)",
            "value": 25516.343587239582,
            "unit": "ns",
            "range": "± 351.188970912034"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.IntRoundTripAsync(LowAllocationProfile: True)",
            "value": 19674.028544108074,
            "unit": "ns",
            "range": "± 183.4251802140035"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.IpcRoundTripBenchmarks.StructPayloadRoundTripAsync(LowAllocationProfile: True)",
            "value": 20764.251627604168,
            "unit": "ns",
            "range": "± 233.78301675554897"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.MessagePackPayloadBenchmarks.SerializeStructPayload",
            "value": 24.74938686688741,
            "unit": "ns",
            "range": "± 0.049227894393193396"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.MessagePackPayloadBenchmarks.DeserializeStructPayload",
            "value": 32.509723802407585,
            "unit": "ns",
            "range": "± 0.3667484042901868"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Int32)",
            "value": 5.57819739729166,
            "unit": "ns",
            "range": "± 0.015305052522657816"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Int32)",
            "value": 34.10493660966555,
            "unit": "ns",
            "range": "± 0.14805189004998653"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Int32)",
            "value": 14.081331431865692,
            "unit": "ns",
            "range": "± 0.03473743417654676"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Int32)",
            "value": 38.19887891411781,
            "unit": "ns",
            "range": "± 0.13733680178464838"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: String)",
            "value": 13.390519797801971,
            "unit": "ns",
            "range": "± 0.037352472556556715"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: String)",
            "value": 65.56232607364655,
            "unit": "ns",
            "range": "± 0.1851342057622507"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: String)",
            "value": 29.381043295065563,
            "unit": "ns",
            "range": "± 0.15055740749663218"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: String)",
            "value": 79.33464080095291,
            "unit": "ns",
            "range": "± 0.12233674994857696"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Enum)",
            "value": 5.629239169259866,
            "unit": "ns",
            "range": "± 0.013145835858155755"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Enum)",
            "value": 34.52428441246351,
            "unit": "ns",
            "range": "± 0.11903626053504147"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Enum)",
            "value": 14.389424403508505,
            "unit": "ns",
            "range": "± 0.08117174954933341"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Enum)",
            "value": 38.98256249229113,
            "unit": "ns",
            "range": "± 0.4905781258751303"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: ListInt32)",
            "value": 39.29155247410139,
            "unit": "ns",
            "range": "± 0.10202485438010098"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: ListInt32)",
            "value": 271.4287271499634,
            "unit": "ns",
            "range": "± 0.47015049580517354"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: ListInt32)",
            "value": 32.82524311542511,
            "unit": "ns",
            "range": "± 0.10963324100240066"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: ListInt32)",
            "value": 332.57440360387164,
            "unit": "ns",
            "range": "± 2.808536183875057"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: Dto)",
            "value": 26.277835528055828,
            "unit": "ns",
            "range": "± 0.15384555250825488"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: Dto)",
            "value": 189.57458527882895,
            "unit": "ns",
            "range": "± 0.14260738543824303"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: Dto)",
            "value": 34.18288620313009,
            "unit": "ns",
            "range": "± 0.07130094284810391"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: Dto)",
            "value": 218.49019559224448,
            "unit": "ns",
            "range": "± 1.4750023468236502"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: AnonymousDto)",
            "value": 26.555170973141987,
            "unit": "ns",
            "range": "± 0.024696865185602362"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: AnonymousDto)",
            "value": 341.3215244611104,
            "unit": "ns",
            "range": "± 0.6792518182953936"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: AnonymousDto)",
            "value": 43.55986261367798,
            "unit": "ns",
            "range": "± 0.11723393550211363"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: AnonymousDto)",
            "value": 498.3430821100871,
            "unit": "ns",
            "range": "± 5.278693622868279"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.Encode(Projection: WholeEvent)",
            "value": 29.6634940803051,
            "unit": "ns",
            "range": "± 0.43585715531205016"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvoke(Projection: WholeEvent)",
            "value": 258.91085322697955,
            "unit": "ns",
            "range": "± 0.38417291134027676"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.DecodeInvokeGenerated(Projection: WholeEvent)",
            "value": 26.100815147161484,
            "unit": "ns",
            "range": "± 0.015457367148123504"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Ipc.RunLocal.RunLocalPushBenchmarks.RoundTrip(Projection: WholeEvent)",
            "value": 284.9153814315796,
            "unit": "ns",
            "range": "± 0.3306688784685171"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 100, DuplicateLiterals: False)",
            "value": 142115.54711914062,
            "unit": "ns",
            "range": "± 119.1597764338499"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 100, DuplicateLiterals: True)",
            "value": 139702.40014648438,
            "unit": "ns",
            "range": "± 324.9290736604149"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 1000, DuplicateLiterals: False)",
            "value": 1506120.7975260417,
            "unit": "ns",
            "range": "± 19684.898024747556"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 1000, DuplicateLiterals: True)",
            "value": 1517733.6705729167,
            "unit": "ns",
            "range": "± 29662.530421912765"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 5000, DuplicateLiterals: False)",
            "value": 8326502.296875,
            "unit": "ns",
            "range": "± 97055.34821628219"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Json.JsonImportBenchmarks.Import(StatementCount: 5000, DuplicateLiterals: True)",
            "value": 8130151.125,
            "unit": "ns",
            "range": "± 29424.853247799572"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 100)",
            "value": 5483173.510416667,
            "unit": "ns",
            "range": "± 622948.2761268872"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 1000)",
            "value": 67452685.39999999,
            "unit": "ns",
            "range": "± 3780688.8472333807"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginAnalyzerHelperGraphBenchmarks.AnalyzeHelperChain(HelperCount: 10000)",
            "value": 949507237,
            "unit": "ns",
            "range": "± 8944735.714274012"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 10)",
            "value": 396066.9469401042,
            "unit": "ns",
            "range": "± 2278.2472268746305"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 100)",
            "value": 1756683.513671875,
            "unit": "ns",
            "range": "± 5188.372570608462"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.PluginAnalyzer.PluginPackageGeneratorScaleBenchmarks.RunGenerators(KernelCount: 500)",
            "value": 7896975.848958333,
            "unit": "ns",
            "range": "± 27404.389636140906"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.OneProperty",
            "value": 9.995935946702957,
            "unit": "ns",
            "range": "± 0.02587109256650419"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.FiveProperties",
            "value": 27.984968264897663,
            "unit": "ns",
            "range": "± 0.131228061158527"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.ConventionEventAdapterBenchmarks.TwentyProperties",
            "value": 102.86927366256714,
            "unit": "ns",
            "range": "± 0.24545588026761653"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.GetSettings(Iterations: 1000)",
            "value": 160779.10986328125,
            "unit": "ns",
            "range": "± 859.4696552140564"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.SetSettings(Iterations: 1000)",
            "value": 255651.3084309896,
            "unit": "ns",
            "range": "± 1466.63155326302"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.GetSettings(Iterations: 100000)",
            "value": 17243161.010416668,
            "unit": "ns",
            "range": "± 36337.55305904189"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Plugins.LiveSettingProxyBenchmarks.SetSettings(Iterations: 100000)",
            "value": 25193596.864583332,
            "unit": "ns",
            "range": "± 58164.63915035113"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.InstallMaterializeAvalonia(Nodes: 100)",
            "value": 3081171.2604166665,
            "unit": "ns",
            "range": "± 794476.6498139546"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.RepeatedStateOnlyRendererUpdate(Nodes: 100)",
            "value": 131027.9365234375,
            "unit": "ns",
            "range": "± 6991.584369412789"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.NativeTextInputRoundtrip(Nodes: 100)",
            "value": 158494.4763997396,
            "unit": "ns",
            "range": "± 8431.832404027373"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.KeyedListUpdate(Nodes: 100)",
            "value": 281123.7154947917,
            "unit": "ns",
            "range": "± 9942.492391816444"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.InstallMaterializeAvalonia(Nodes: 1000)",
            "value": 6146565.71875,
            "unit": "ns",
            "range": "± 65719.57474313647"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.RepeatedStateOnlyRendererUpdate(Nodes: 1000)",
            "value": 473817.05859375,
            "unit": "ns",
            "range": "± 40516.86550136228"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.NativeTextInputRoundtrip(Nodes: 1000)",
            "value": 432931.3580729167,
            "unit": "ns",
            "range": "± 71511.90050522193"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiAvaloniaBenchmarks.KeyedListUpdate(Nodes: 1000)",
            "value": 360582.0983072917,
            "unit": "ns",
            "range": "± 55650.16096038231"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.Validate(Nodes: 100)",
            "value": 12223.539728800455,
            "unit": "ns",
            "range": "± 49.41469776945864"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.Import(Nodes: 100)",
            "value": 775447.5572916666,
            "unit": "ns",
            "range": "± 198786.50439221694"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.InstallMaterialize(Nodes: 100)",
            "value": 1100535.3776041667,
            "unit": "ns",
            "range": "± 186202.6189595173"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.LocalButton(Nodes: 100)",
            "value": 46288.84547932943,
            "unit": "ns",
            "range": "± 118.00598924217587"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.RemoteButton(Nodes: 100)",
            "value": 34049.33953857422,
            "unit": "ns",
            "range": "± 372.0441135522786"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.TwoWayText(Nodes: 100)",
            "value": 31766.30263264974,
            "unit": "ns",
            "range": "± 153.8179997479284"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.Batch100Slots(Nodes: 100)",
            "value": 37384.91337076823,
            "unit": "ns",
            "range": "± 70.26160434613838"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.RejectOverLimit(Nodes: 100)",
            "value": 1634.524923960368,
            "unit": "ns",
            "range": "± 6.133254657870454"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.Validate(Nodes: 1000)",
            "value": 88834.78769938152,
            "unit": "ns",
            "range": "± 145.1862621283511"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.Import(Nodes: 1000)",
            "value": 3387990.2916666665,
            "unit": "ns",
            "range": "± 497941.9995052699"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.InstallMaterialize(Nodes: 1000)",
            "value": 7173436.34375,
            "unit": "ns",
            "range": "± 590027.0449409642"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.LocalButton(Nodes: 1000)",
            "value": 131365.90185546875,
            "unit": "ns",
            "range": "± 946.683264412581"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.RemoteButton(Nodes: 1000)",
            "value": 113952.07816569011,
            "unit": "ns",
            "range": "± 298.6185661339367"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.TwoWayText(Nodes: 1000)",
            "value": 119976.21455891927,
            "unit": "ns",
            "range": "± 111.26619055705184"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.Batch100Slots(Nodes: 1000)",
            "value": 121428.9335123698,
            "unit": "ns",
            "range": "± 309.287043510882"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBenchmarks.RejectOverLimit(Nodes: 1000)",
            "value": 1661.825928370158,
            "unit": "ns",
            "range": "± 4.59312714920369"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.InstallAttachDetach(Nodes: 10, Items: 100)",
            "value": 1573662.0442708333,
            "unit": "ns",
            "range": "± 270698.3851869338"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.DisconnectReconnect(Nodes: 10, Items: 100)",
            "value": 3470661.1276041665,
            "unit": "ns",
            "range": "± 851023.5768713047"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.LocalButton(Nodes: 10, Items: 100)",
            "value": 68350.85510253906,
            "unit": "ns",
            "range": "± 78.27248166034958"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.StateOnlyRerender(Nodes: 10, Items: 100)",
            "value": 65582.6719563802,
            "unit": "ns",
            "range": "± 269.34710731632237"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.BrowserTextAdmission(Nodes: 10, Items: 100)",
            "value": 117146.85400390625,
            "unit": "ns",
            "range": "± 1629.7055022395095"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.Batch100Slots(Nodes: 10, Items: 100)",
            "value": 58900.16929117838,
            "unit": "ns",
            "range": "± 81.28092910799536"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.KeyedReorder(Nodes: 10, Items: 100)",
            "value": 78748.85994466145,
            "unit": "ns",
            "range": "± 112.95409674669952"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.InstallAttachDetach(Nodes: 10, Items: 1000)",
            "value": 4956330.872395833,
            "unit": "ns",
            "range": "± 377423.41133000236"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.DisconnectReconnect(Nodes: 10, Items: 1000)",
            "value": 4311997.114583333,
            "unit": "ns",
            "range": "± 180660.452584432"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.LocalButton(Nodes: 10, Items: 1000)",
            "value": 314151.83707682294,
            "unit": "ns",
            "range": "± 1841.4166979465465"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.StateOnlyRerender(Nodes: 10, Items: 1000)",
            "value": 412001.1907552083,
            "unit": "ns",
            "range": "± 812.1610032818216"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.BrowserTextAdmission(Nodes: 10, Items: 1000)",
            "value": 562854.0924479166,
            "unit": "ns",
            "range": "± 1244.1884347820765"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.Batch100Slots(Nodes: 10, Items: 1000)",
            "value": 298956.89111328125,
            "unit": "ns",
            "range": "± 348.2142755295749"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.KeyedReorder(Nodes: 10, Items: 1000)",
            "value": 565526.9837239584,
            "unit": "ns",
            "range": "± 1418.959256346802"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.InstallAttachDetach(Nodes: 100, Items: 100)",
            "value": 3324374.4596354165,
            "unit": "ns",
            "range": "± 152922.70696799364"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.DisconnectReconnect(Nodes: 100, Items: 100)",
            "value": 6576153.794270833,
            "unit": "ns",
            "range": "± 713711.4398578958"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.LocalButton(Nodes: 100, Items: 100)",
            "value": 76143.60640462239,
            "unit": "ns",
            "range": "± 170.66260234701159"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.StateOnlyRerender(Nodes: 100, Items: 100)",
            "value": 109978.24650065105,
            "unit": "ns",
            "range": "± 31.578269853956495"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.BrowserTextAdmission(Nodes: 100, Items: 100)",
            "value": 207934.52408854166,
            "unit": "ns",
            "range": "± 12838.329515871746"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.Batch100Slots(Nodes: 100, Items: 100)",
            "value": 66275.33687337239,
            "unit": "ns",
            "range": "± 217.8947870369353"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.KeyedReorder(Nodes: 100, Items: 100)",
            "value": 115293.79516601562,
            "unit": "ns",
            "range": "± 457.63410829000844"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.InstallAttachDetach(Nodes: 100, Items: 1000)",
            "value": 6214493.796875,
            "unit": "ns",
            "range": "± 908567.0306186288"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.DisconnectReconnect(Nodes: 100, Items: 1000)",
            "value": 6492806.510416667,
            "unit": "ns",
            "range": "± 120601.14283310687"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.LocalButton(Nodes: 100, Items: 1000)",
            "value": 330994.2682291667,
            "unit": "ns",
            "range": "± 1735.6743763030781"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.StateOnlyRerender(Nodes: 100, Items: 1000)",
            "value": 468585.79215494794,
            "unit": "ns",
            "range": "± 976.3297349803237"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.BrowserTextAdmission(Nodes: 100, Items: 1000)",
            "value": 662178.4231770834,
            "unit": "ns",
            "range": "± 5484.42229508184"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.Batch100Slots(Nodes: 100, Items: 1000)",
            "value": 320285.04931640625,
            "unit": "ns",
            "range": "± 261.5590511003488"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.KeyedReorder(Nodes: 100, Items: 1000)",
            "value": 613148.7010091146,
            "unit": "ns",
            "range": "± 1300.406455966807"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.InstallAttachDetach(Nodes: 1000, Items: 100)",
            "value": 6425175.104166667,
            "unit": "ns",
            "range": "± 897560.2104420611"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.DisconnectReconnect(Nodes: 1000, Items: 100)",
            "value": 8350475.390625,
            "unit": "ns",
            "range": "± 15272.418547204823"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.LocalButton(Nodes: 1000, Items: 100)",
            "value": 164923.35677083334,
            "unit": "ns",
            "range": "± 334.4651872787059"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.StateOnlyRerender(Nodes: 1000, Items: 100)",
            "value": 1024708.3548177084,
            "unit": "ns",
            "range": "± 1504.0106994475755"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.BrowserTextAdmission(Nodes: 1000, Items: 100)",
            "value": 1745975.1783854167,
            "unit": "ns",
            "range": "± 18689.349133711243"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.Batch100Slots(Nodes: 1000, Items: 100)",
            "value": 149354.95768229166,
            "unit": "ns",
            "range": "± 248.26896554570237"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.KeyedReorder(Nodes: 1000, Items: 100)",
            "value": 806858.4794921875,
            "unit": "ns",
            "range": "± 2581.938359493785"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.InstallAttachDetach(Nodes: 1000, Items: 1000)",
            "value": 7649119.614583333,
            "unit": "ns",
            "range": "± 1005282.5119954495"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.DisconnectReconnect(Nodes: 1000, Items: 1000)",
            "value": 11332036.015625,
            "unit": "ns",
            "range": "± 49377.34813209253"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.LocalButton(Nodes: 1000, Items: 1000)",
            "value": 434208.92529296875,
            "unit": "ns",
            "range": "± 4125.476113061583"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.StateOnlyRerender(Nodes: 1000, Items: 1000)",
            "value": 1430201.634765625,
            "unit": "ns",
            "range": "± 2619.2816261296603"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.BrowserTextAdmission(Nodes: 1000, Items: 1000)",
            "value": 2421925.5989583335,
            "unit": "ns",
            "range": "± 77380.91620652672"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.Batch100Slots(Nodes: 1000, Items: 1000)",
            "value": 391675.94189453125,
            "unit": "ns",
            "range": "± 961.1986366690674"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiBlazorBenchmarks.KeyedReorder(Nodes: 1000, Items: 1000)",
            "value": 1335231.0188802083,
            "unit": "ns",
            "range": "± 4999.639365297917"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiGridBenchmarks.UpdateSparseGridRow(Nodes: 100)",
            "value": 108277.73876953125,
            "unit": "ns",
            "range": "± 3049.15503740116"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.UI.UiGridBenchmarks.UpdateSparseGridRow(Nodes: 1000)",
            "value": 409065.7565104167,
            "unit": "ns",
            "range": "± 2712.7395234608043"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 100)",
            "value": 85340.56481933594,
            "unit": "ns",
            "range": "± 43.727021714519125"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 1000)",
            "value": 758292.9666341146,
            "unit": "ns",
            "range": "± 10815.93749227676"
          },
          {
            "name": "DotBoxD.Kernels.Benchmarks.Verifier.GeneratedVerifierCallBenchmarks.VerifyRepeatedRuntimeCalls(CallCount: 10000)",
            "value": 8413108.536458334,
            "unit": "ns",
            "range": "± 122935.63994714648"
          }
        ]
      }
    ]
  }
}