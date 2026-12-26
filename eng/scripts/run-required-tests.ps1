param(
    [Parameter(Mandatory = $true)]
    [string] $Project,
    [string] $Configuration = "Release",
    [switch] $NoBuild,
    [Parameter(Mandatory = $true)]
    [string[]] $RequiredFullyQualifiedNameContains,
    [hashtable] $MinimumExecutedTestsByGroup = @{}
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$projectPath = if ([System.IO.Path]::IsPathRooted($Project)) {
    $Project
} else {
    Join-Path $root $Project
}

if (-not (Test-Path -LiteralPath $projectPath)) {
    throw "Test project does not exist: $projectPath"
}

$requiredNames = @($RequiredFullyQualifiedNameContains | Where-Object {
    -not [string]::IsNullOrWhiteSpace($_)
})
if ($requiredNames.Count -eq 0) {
    throw "At least one required test name must be provided."
}

$defaultMinimums = @{
    Nonlocal_handler_writes_fail_closed_at_compile_time = 6
    Local_parameter_and_discard_writes_keep_their_execution_semantics = 6
    Narrowing_compound_handler_writes_fail_closed_at_compile_time = 5
    Widening_compound_handler_writes_preserve_numeric_execution = 5
    Earlier_input_echoes_preserve_newer_native_edits = 4
    Mutable_collection_aliases_fail_closed_at_compile_time = 8
    Using_declarations_fail_closed_in_every_handler_scope = 2
    Unaliased_mutation_and_ordinary_value_locals_preserve_execution = 4
    Reference_and_user_defined_equality_fail_closed_at_compile_time = 6
    Scalar_equality_preserves_execution_in_both_kernel_modes = 8
    Short_circuit_operands_requiring_temporaries_fail_closed_at_compile_time = 4
    Explicit_guards_and_simple_lazy_operands_preserve_both_kernel_modes = 8
    Eager_operands_preserve_native_host_call_order_in_both_kernel_modes = 10
    Earlier_operand_failure_prevents_later_host_calls = 4
    Collection_receivers_precede_index_temporaries = 6
    Failed_collection_receivers_prevent_index_host_calls = 6
    Decimal_wire_equality_fails_closed_at_compile_time = 4
    Framework_wire_comparisons_without_scalar_identity_fail_closed = 6
    Unsigned_enum_ordering_fails_closed_at_compile_time = 6
    Enum_equality_and_signed_ordering_preserve_both_kernel_modes = 10
    User_defined_operator_operand_conversions_fail_closed = 13
    Built_in_operator_operand_widening_preserves_both_kernel_modes = 6
    Opaque_or_overlapping_DTO_storage_fails_closed_during_generation = 9
    Source_visible_fields_preserve_execution_in_both_kernel_modes = 6
    Live_settings_fail_closed_in_UI_handlers_and_inlined_helpers = 6
    Parameters_named_like_live_settings_preserve_both_kernel_modes = 4
    Unsupported_host_receivers_and_scoped_handles_fail_closed = 11
    Explicit_host_arguments_preserve_capture_and_both_kernel_modes = 6
    Enum_arithmetic_requiring_underlying_width_conversion_fails_closed = 11
    Enum_comparisons_and_matching_width_arithmetic_preserve_both_modes = 6
    Unused_handler_parameters_never_collide_with_generated_locals = 8
    Both_kernel_modes_use_ordinary_validation_and_metering = 2
    Nontrivial_DTO_construction_and_accessors_fail_closed = 17
    Plain_stored_DTOs_preserve_native_execution_in_both_modes = 16
    Unsupported_operator_semantics_fail_closed_during_generation = 14
    Connection_close_and_host_shutdown_release_idle_sessions = 3
    Renderer_failure_closes_admission_before_queued_operations_can_enter = 4
    Canonical_kernel_expansion_obeys_the_independent_byte_limit = 3
    File_local_handler_containers_have_actionable_diagnostics = 2
    Null_items_properties_report_validation_errors_for_objects_and_wire = 2
    Handwritten_facets_do_not_require_generation_container_shapes = 3
    Unused_kernels_still_require_a_supported_scalar_result = 2
    Cancellation_during_remote_reply_gate_wait_obeys_deadline_and_caller_lifetime = 2
    Accessible_inherited_handwritten_facets_win_while_private_members_allow_generation = 3
    User_defined_scalar_return_conversions_fail_closed_for_expression_and_block_bodies = 2
    Built_in_numeric_return_conversions_execute_for_expression_and_block_bodies = 2
    PluginConnectionHostLifetimeTests = 5
    MemberPlatformMetadataParityTests = 6
    ForeignMemberAttributeIdentityTests = 11
    SafeFileSystemTests = 8
    SafeFileSystemWriteTests = 11
    SafeFileSystemReparsePointTests = 4
    FileExtensionPolicyTests = 2
    PathUriLiteralValidationTests = 29
    CompiledArtifactGuardTests = 16
    CompiledAsyncCapabilityParityTests = 4
    CompiledAsyncSynchronizationContextParityTests = 1
    CompiledAwaitPumpAllocationTests = 3
    CompiledAwaitPumpLifecycleTests = 10
    CompiledAwaitPumpScopeAllocationTests = 1
    CompiledAwaitPumpScopeTests = 6
    CompiledAwaitPumpLegacyScopeTests = 2
    AuditObserverLifetimeTests = 9
    AuditObserverPublicationTests = 5
    AuditObserverPublicationAllocationTests = 9
    ExecutionAuditSnapshotTests = 26
    ExecutionAuditSnapshotAllocationTests = 7
    AuditFieldSnapshotTests = 26
    AuditFieldSnapshotAllocationTests = 6
    CompiledRuntimeQuotaTests = 1
    CompiledCacheAuditTests = 1
    CompiledCacheConcurrencyTests = 4
    CompiledCacheFailureObservationTests = 10
    CompiledObserverContextLifetimeTests = 5
    CompiledObserverContextFlowTests = 10
    CompiledCacheCancellationRecoveryTests = 10
    CompiledProviderLifetimeTests = 10
    CompiledProviderDisposalAdmissionTests = 7
    CompiledArtifactDisposalTests = 4
    PreparedPlanMetadataValidationTests = 16
    ExecutionPlanSealEqualityTests = 21
    ExecutionPlanSealAllocationTests = 3
    PreparedPlanCacheLifetimeTests = 8
    PreparedPlanCacheAllocationTests = 2
    WorkerPlanCacheLifetimeTests = 5
    WorkerPlanCacheReuseTests = 5
    WorkerPlanCacheAllocationTests = 2
    WorkerHostLifetimeTests = 5
    WorkerHostCreationDisposalTests = 1
    ConfiguredWorkerLifetimeTests = 16
    ConfiguredWorkerPendingCallTests = 3
    WorkerFailureObservationTests = 8
    WorkerObserverContextLifetimeTests = 4
    WorkerCancellationRecoveryTests = 12
    WorkerPendingCallAllocationTests = 1
    CompiledCacheEntrypointTests = 1
    CompiledCacheMetadataTests = 3
    CompiledCacheRootGuardTests = 6
    PersistentCacheRootCreationTests = 4
    SandboxHostCompiledNoAuditStateColdHostAllocationTests = 1
    CompiledCacheTests = 10
    BranchMergeScopeTests = 2
    CacheKeyIdentityTests = 5
    VerifierAttackMatrixTests = 7
    VerifierDocumentedAttackMatrixTests = 6
    Verifier_rejects_starg_argument_mutation_opcode = 1
    VerifierLoopMeteringTests = 1
    VerifierManifestIdentityTests = 16
    VerifierMemberSignatureTests = 5
    BindingRegistryHardeningTests = 12
    ExecutionModeSelectorBoundaryTests = 3
    ExecutionModeSelectorTests = 7
    InterpreterFailureBoundaryTests = 4
    InterpreterPostCancellationBoundaryTests = 2
    InterpreterResultValidationCompatibilityTests = 5
    InterpreterResultValidationTests = 15
    InterpreterRunSummarySecurityValidationTests = 5
    InterpreterDebugTraceSecurityValidationTests = 5
    InterpreterBindingAuditSecurityValidationTests = 6
    InterpreterQuotaAuditEvidenceValidationTests = 4
    InterpreterInterruptedAuditEvidenceTests = 9
    InterpreterRetainedAuditTrailTests = 18
    InterpreterGrantAuditEvidenceTests = 7
    RunGrantWindowTests = 2
    WorkerIsolationTests = 11
    WorkerQuotaResultValidationTests = 2
    WorkerAuditValidationTests = 11
    WorkerResultHardeningTests = 11
    Fix_CI_0001_Tests = 2
    JsonApiSurfaceTests = 1
    PublicModelImmutabilityTests = 5
    PluginPackageJsonTests = 23
    PluginPackageValidationTests = 22
    PluginInputAllocationTests = 9
    KernelRegistryLookupConsistencyTests = 1
    PluginTypedLiveSettingViewTests = 4
    EventIndexTrustBoundaryTests = 7
    CapabilityPolicySplitTests = 7
    CapabilityPatternAllocationTests = 6
    CapabilityRevocationAllocationTests = 2
    PluginLiveUpdateModeTests = 2
    PendingLiveUpdateQueueTests = 5
    LiveSettingExactRangeTests = 19
    LiveContextInheritanceTests = 10
    LivePropertyCacheLifetimeTests = 3
    HostServiceReturnReaderLifetimeTests = 4
    EventCapabilityCacheLifetimeTests = 3
    ServerExtensionVoidProxyAllocationTests = 1
    ServerExtensionVoidProxyTests = 3
    ServerExtensionValueTaskProxyAllocationTests = 1
    ServerExtensionValueTaskProxyTests = 3
    GameServerCancellationDiagnosticTests = 4
    GameServerDiagnosticFailureTests = 6
    GameServerPolicyTests = 4
    MarshallerCacheLifetimeTests = 18
    MarshallerCacheAllocationTests = 10
    ParameterReaderCacheLifetimeTests = 3
    Fix_PAL_0029_Tests = 4
    CompiledExpectedKeyCacheLifetimeTests = 3
    CompiledExecutableCacheHitAllocationTests = 1
    CompiledLiteralTypeCacheTests = 1
    ParameterReaderBoxingAllocationTests = 8
    ParameterReaderDecimalConversionTests = 2
    ParameterReaderFormattableAllocationTests = 9
    ParameterReaderFormattableCompatibilityTests = 7
    ParameterReaderFormattableLifetimeTests = 3
    HookChainInterceptorRuntimeSurpriseTests = 2
    HookChainRuntimeTests = 11
    SubscriptionRuntimeTests = 9
    RegistryFanoutConcurrencyTests = 6
    RemoteRunLocalChainRuntimeTests = 74
    RemoteRunLocalValidationTests = 9
    GeneratedRemoteHookChainFallbackTests = 38
    PluginAnalyzerEnumerableDtoValidationTests = 1
    PluginAnalyzerLiveSettingTypeValidationTests = 2
    ServerExtensionGeneratedContextParameterTests = 4
    LoweringFailClosedInvariantTests = 3
    LoweringNegativeShapeMatrixTests = 5
    PluginAnalyzerHookChainTests = 9
    PluginAnalyzerHookChainCustomStageTests = 2
    PluginAnalyzerHookChainDiagnosticTests = 5
    PluginAnalyzerHookChainFileLocalDiagnosticsTests = 3
    PluginAnalyzerHookChainRemoteAliasTests = 8
    PluginAnalyzerHookChainRemoteControlFlowTests = 10
    PluginAnalyzerHookChainRemoteGeneratedChainTests = 8
    PluginAnalyzerHookChainRemoteNullForgivingTests = 3
    PluginAnalyzerHookChainRemoteRefAliasTests = 2
    PluginAnalyzerHookChainRemoteStagedUseTests = 7
    PluginAnalyzerHookChainResultRegistrationTests = 10
    PluginAnalyzerHookChainResultValidationTests = 9
    PluginAnalyzerHookChainTerminalTests = 9
    InvokeAsyncGenerationTests = 7
    InvokeAsyncImplicitCaptureWeaverTests = 2
    InvokeAsyncSurpriseGenerationTests = 10
    InvokeAsyncGeneratedReceiverSurpriseTests = 15
    InvokeAsyncGeneratedReceiverFacadeTests = 12
    InvokeAsyncGeneratedBuilderAliasTests = 2
    InvokeAsyncGeneratedCodeRegressionTests = 12
    InvokeAsyncGeneratedFallbackTypeInferenceTests = 2
    InvokeAsyncGeneratedFallbackHostBindingOverloadTests = 3
    InvokeAsyncCommonReturnInferenceTests = 7
    InvokeAsyncReturnConversionBoundaryTests = 21
    InvokeAsyncCollectionSinkConversionBoundaryTests = 5
    InvokeAsyncObjectSinkConversionBoundaryTests = 8
    InvokeAsyncRemainingSinkConversionBoundaryTests = 14
    InvokeAsyncFloatConversionBoundaryTests = 4
    InvokeAsyncSingleRuntimeOperationBoundaryTests = 30
    InvokeAsyncGeneratedFacadeContextualReturnTests = 13
    InvokeAsyncNamedLambdaManualIrTests = 6
    InvokeAsyncInheritedManualIrConversionTests = 1
    InvokeAsyncNullIrArgumentRecognitionTests = 10
    InvokeAsyncArrayRegressionTests = 1
    InvokeAsyncCaptureAliasRegressionTests = 1
    InvokeAsyncDtoConstructorSelectionRegressionTests = 2
    InvokeAsyncScalarDecodeRuntimeTests = 4
    InvokeAsyncDateTimeRuntimeTests = 3
    InvokeAsyncFrameworkStructRuntimeTests = 1
    InvokeAsyncCaptureBagRuntimeTests = 2
    InvokeAsyncMapReturnRuntimeTests = 1
    InvokeAsyncObjectInitializerOrderTests = 1
    InvokeAsyncInstallCancellationRuntimeTests = 2
    HostServiceBindingContractTests = 6
    PluginAnalyzerForbiddenApiReachabilityTests = 7
    PluginAnalyzerForbiddenApiConstructorReachabilityTests = 3
    PluginAnalyzerForbiddenApiScopeTests = 2
    PluginAnalyzerKernelMethodTests = 10
    PluginAnalyzerKernelMethodProjectionRegressionTests = 1
    PluginAnalyzerKernelMethodSurpriseRegressionTests = 8
    PluginAnalyzerKernelMethodEnumDefaultRegressionTests = 1
    PluginAnalyzerKernelMethodImplicitThisRegressionTests = 1
    AnalyzerDefaultValueEmitterMatrixTests = 18
    PluginAnalyzerKernelMethodDescriptor = 33
    PluginServerFacadeRegressionTests = 3
    PluginServerMemberShapeRegressionTests = 17
    PluginServerSurpriseRegressionTests = 16
    PluginServerCollisionRegressionTests = 10
    PluginServerControlServiceTests = 4
    PluginServerContextContractTests = 29
    PluginServerTargetShapeRegressionTests = 4
    PluginServerSurfaceCollisionRegressionTests = 4
    PluginServerReturnFlowAttributeSurpriseTests = 2
    PluginServerParameterContractSurpriseTests = 1
    ServerExtensionProxyAsyncTests = 4
    ServerExtensionProxyCancellationTests = 1
    ServerExtensionProxyNullableContractTests = 5
    RpcKernelGenerationTests = 13
    RpcKernelPackageValidationTests = 7
    RpcKernelLiveSettingRuntimeTests = 2
    RpcKernelMethodGenerationTests = 7
    RpcKernelMethodContextHelperRegressionTests = 1
    RpcKernelNamedArgumentGenerationTests = 4
    RpcKernelNumericConversionGenerationTests = 5
    RpcKernelObjectCreationValidationTests = 2
    RegistrationAccumulatorAssignableChildTests = 2
    RegistrationAccumulatorGenerationTests = 7
    RegistrationAccumulatorInheritedChildTests = 3
    RegistrationAccumulatorNullableConstraintTests = 1
    ServerExtensionInlineScopedHandleTests = 6
    ServerExtensionReceiverAuthoritySurpriseTests = 5
    ServerExtensionClientAccessibilityTests = 5
    ServerExtensionSurpriseRegressionTests = 14
    ServerExtensionMethodRegressionTests = 6
    ServerExtensionDerivedDtoRegressionTests = 3
    ServerExtensionLoweringSurpriseTests = 8
    ServerExtensionBranchLocalRegressionTests = 2
    ServerExtensionGeneratedDtoReaderRegressionTests = 11
    ServerExtensionClientNoPayloadValidationTests = 1
    ServerExtensionClientContractSurpriseTests = 5
    ServerExtensionClientDecodeSurpriseTests = 2
    ServerExtensionClientProxySurpriseTests = 7
    ServerExtensionClientReturnAttributeSurpriseTests = 3
    ServerExtensionClientProxyValidationTests = 8
    ServerExtensionDateTimeSupportTests = 4
    ServerExtensionNullableDateTimeSupportTests = 7
    ServerExtensionDecimalSupportTests = 4
    ServerExtensionTimeSpanSupportTests = 6
    KernelRpcMarshallerSurpriseTests = 27
    KernelRpcMarshallerReadonlyCollectionTests = 2
    ServerExtensionUnsupportedFrameworkStructTests = 1
    KernelRpcMarshallerDtoOrderTests = 18
    KernelRpcValueTests = 15
    KernelRpcBinaryCodecTests = 22
    RpcEnvelopeValidationTests = 5
    NoPayloadProtocolSurpriseTests = 5
    RequestEnvelopeMessageIdMismatch_ReturnsProtocolError = 1
    InvokeAsync_ResponseEnvelopeMessageIdMismatch_FaultsRequestWithProtocolException = 1
    InstanceRegistryTests = 8
    InstanceRegistryLeaseRegressionTests = 4
    RpcStreamHandleEnvelopeValidationTests = 13
    RpcStreamCancellationCallbackTests = 3
    RpcPipeAttachmentCancellationTests = 2
    MessageSizeConfigurationTests = 13
    UnknownStreamComplete_ReportsProtocolError = 1
    UnknownStreamError_ReportsProtocolError = 1
    ForwardedRemoteStreamError_PreservesOriginalRemoteType = 1
    ClientTransportConnectionLifecycleTests = 4
    SingleConnectionTransportCoverageTests = 8
    SingleConnectionServerTransportLifecycleRegressionTests = 5
    NamedPipeServerTransportCancellationRegressionTests = 2
    NamedPipeServerLifecycleRaceTests = 2
    TcpServerLifecycleRaceTests = 2
    TcpServerRestartAcceptTests = 3
    UnsupportedShapeCoverageTests = 8
    UnsupportedDtoConstructibilityTests = 1
    UnsupportedDtoPayloadShapeTests = 5
    UnsupportedTransportPayloadShapeTests = 3
    SubServiceAvailabilityTests = 5
    SubServiceReturnedPropertyScopeTests = 1
    SubServicePropertyInheritanceTests = 8
    NullableSubServiceTests = 5
    FloatingPointSpecialDefaults_ArePreservedInGeneratedSurface = 1
    ParamsParameters_ArePreservedInGeneratedProxySurface = 1
    CallerInfoAttributes_ArePreservedInGeneratedServiceSurface = 1
    NullableFlowParameterAttributes_ArePreservedInGeneratedServiceSurface = 1
    ReturnFlowAttributes_ArePreservedOnProxyMethods = 1
    CallerArgumentExpression_TargetingCancellationToken_RemainsValidOnAsyncSibling = 1
    GenericServiceMethod_WithRefStructAntiConstraint_PreservesConstraintOnProxyStub = 1
    GeneratedFactoryRegistryDefaultValueTests = 5
    ServiceDefaultValueEmitterMatrixTests = 7
    GeneratedFactoryRegistryImmutabilityTests = 3
    GeneratedDispatcherSurfaceTests = 1
    GeneratedReadonlyCollectionReaderTests = 2
    RpcKernelCollectionReturnConversionTests = 20
    ServerExtensionMapTypeSupportTests = 8
    ServerExtensionMapBodyLoweringTests = 4
    HookResultBuilderHintNameRegressionTests = 1
    HookResultBuilderKeywordFieldTests = 1
    ServerExtensionEnumOverflowRegressionTests = 1
    Computed_dto_projection_round_trips = 1
    Local_result_install_rejects_manifest_result_type_that_does_not_match_hook_contract = 1
    RegisterLocal_value_only_overload_lowers_and_runs_the_handler = 1
    DtoProjectionTests = 5
    PluginRevocationTests = 4
    Fix_CMP_0012_Tests = 33
    Fix_CMP_0026_Tests = 9
    Fix_API_0027_Tests = 2
    PinnedHttpTransportTests = 3
    SafePinnedHttpResponseDisposalTests = 4
    ExpressionQueryTranslatorTests = 23
    QuerySatisfiabilityTests = 16
    QueryTextTests = 21
    QueryReviewHardeningTests = 25
    QueryComparerHardeningTests = 4
    QueryCustomStringComparerTests = 13
    QueryImmutableCollectionComparerTests = 14
    QuerySortedListComparerTests = 10
    QueryNestedDictionaryComparerTests = 13
    QueryWrappedCollectionComparerTests = 19
    QueryCustomContainsDispatchTests = 51
    QueryLinqContainsTests = 83
    QueryLinqContainsCaptureTests = 34
    QueryHiddenCollectionComparerTests = 70
    QueryFrameworkMembershipCaptureTests = 34
    QueryArrayElementTypeCaptureTests = 64
    QueryNullArraySpanCaptureTests = 34
    QueryComparisonOperatorMethodTests = 30
    QueryScalarOperatorCompatibilityTests = 34
    QueryLogicalOperatorMethodTests = 10
    QueryReferenceComparisonTests = 40
    QueryNaNComparisonTests = 34
    QueryBooleanValueAllocationTests = 4
    EventQueryBooleanRoutingAllocationTests = 11
    QueryBooleanValueTests = 10
    QueryMemberConversionMethodTests = 22
    QueryNumericConversionCompatibilityTests = 36
    EventQueryHandleRetentionTests = 7
    EventQueryDispatcherLifetimeTests = 9
    EventQueryDispatcherLifecycleTests = 5
    QueryEnumConversionTests = 40
    QueryEnumConversionCompatibilityTests = 17
    QuerySpanComparerTests = 27
    QuerySpanComparerCaptureTests = 22
    StreamDedicatedReceiveOperationRetentionTests = 1
    TcpDedicatedReceiveOperationRetentionTests = 1
    ConstructorReplayGuardLifetimeTests = 9
    GeneratedAssemblyCatalogLifetimeTests = 12
    GeneratedAssemblyCatalogAllocationTests = 1
    InstanceRegistryFailureObservationTests = 12
    RpcResponseFailureObservationTests = 16
    PendingResponseFailureObservationTests = 4
    PendingResponseCleanupTests = 8
    RpcOwnedSendFailureObservationTests = 2
    InstanceRegistryLeaseLifetimeTests = 12
    InstanceRegistryDisposalCompletionOrderTests = 20
    RpcRemoteStreamLifetimeTests = 16
    RpcRemoteStreamAllocationTests = 2
    RpcStreamChunkLifetimeTests = 13
    RpcStreamChunkDisposalTests = 8
    RpcRemoteAsyncEnumerableLifetimeTests = 17
    RpcRemoteAsyncEnumerableDisposalTests = 4
    RpcRemoteAsyncEnumerableAllocationTests = 3
    RpcStreamingContextLifetimeTests = 20
    RpcPeerProvideDispatcherTests = 19
    RpcPeerProvideContractCompatibilityTests = 8
    RpcStreamAttachmentLifetimeTests = 23
    RpcStreamAttachmentPeerLifetimeTests = 8
    RpcStreamAttachmentAllocationTests = 5
    RpcPipeSendProgressTests = 28
    RpcPipeSendProgressPeerTests = 2
    RpcPipeChunkingTests = 18
    RpcPipeChunkProgressTests = 12
    RpcPipeChunkingPeerTests = 2
    RpcOutboundRegistrationOwnershipTests = 24
    RpcAttachmentPendingClaimTests = 28
    RpcAttachmentPendingClaimPeerTests = 4
    RpcAttachmentSetupOwnershipTests = 14
    RpcPipeSetupOwnershipTests = 10
    RpcStreamIdWrapTests = 20
    RpcStreamIdAllocationTests = 2
    RpcStreamingContextPeerLifetimeTests = 8
    RpcStreamingContextAccessorLifetimeTests = 6
    QueryCollectionCaptureTests = 4
    QueryCollectionConversionTests = 12
    QuerySpanCollectionConversionTests = 8
    QueryConstantConversionTests = 12
    QueryBooleanConversionTests = 9
    SafeHttpCompletedDnsAllocationTests = 2
    SafeHttpRequestAllocationTests = 2
    SafeHttpCompletedDnsTests = 11
    SafeHttpDnsFailureObservationTests = 12
    SafeHttpDnsObserverContextLifetimeTests = 6
    SafeHttpDnsRecoveryTests = 18
    SafeHttpDnsSnapshotTests = 16
    SafeHttpDnsSnapshotContractTests = 9
    SafeHttpDnsSnapshotAllocationTests = 8
    QueryNumericComparisonAllocationTests = 12
    QueryIncomparableNumericAllocationTests = 30
    QueryFilterValidationAllocationTests = 6
    QueryFieldPathAllocationTests = 15
    MemberValueReaderContractTests = 10
    MemberValueReaderInterfaceTests = 19
    MemberValueReaderCacheLifetimeTests = 6
    MemberValueReaderCacheAllocationTests = 6
    EventQueryDeclaredTypeTests = 10
    MemberValueReaderDeclaredTypeTests = 12
    EventQueryDispatchEdgeCaseTests = 8
    MemberValueReaderHierarchyTests = 18
    EventQueryNumericRoutingTests = 11
    EventQueryNumericRoutingAllocationTests = 1
    EventQueryRoutingBufferTests = 8
    EventQueryStringRoutingAllocationTests = 12
    EventQueryStringRoutingTests = 16
    EventIndexNumericComparisonTests = 18
    EventIndexNumericAllocationTests = 1
    EventIndexMatcherAllocationTests = 4
    DifferentialFuzzTests = 1
}

$resultsDirectory = Join-Path $root "artifacts/test-results/required-tests"
New-Item -ItemType Directory -Force -Path $resultsDirectory | Out-Null

function Read-ExecutedTestsFromTrx {
    param(
        [Parameter(Mandatory = $true)]
        [string] $TrxPath
    )

    [xml] $trx = Get-Content -Raw -LiteralPath $TrxPath
    $definitionsById = @{}
    foreach ($definition in $trx.SelectNodes("//*[local-name()='UnitTest']")) {
        $method = $definition.SelectSingleNode("*[local-name()='TestMethod']")
        $className = if ($null -ne $method) { [string] $method.className } else { "" }
        $methodName = if ($null -ne $method) { [string] $method.name } else { "" }
        $definitionsById[[string] $definition.id] = [pscustomobject] @{
            DisplayName = [string] $definition.name
            FullyQualifiedName = ($className + "." + $methodName).Trim(".")
        }
    }

    $batchExecuted = @()
    foreach ($result in $trx.SelectNodes("//*[local-name()='UnitTestResult']")) {
        if ([string] $result.outcome -eq "NotExecuted") {
            continue
        }

        $definition = $definitionsById[[string] $result.testId]
        if ($null -eq $definition) {
            $definition = [pscustomobject] @{
                DisplayName = [string] $result.testName
                FullyQualifiedName = [string] $result.testName
            }
        }

        $batchExecuted += $definition
    }

    return $batchExecuted
}

$executed = @()
# Keep large required suites out of a single long-lived test host while preserving
# the same aggregate missing/minimum validation below.
$batchSize = 40
for ($offset = 0; $offset -lt $requiredNames.Count; $offset += $batchSize) {
    $end = [Math]::Min($offset + $batchSize - 1, $requiredNames.Count - 1)
    $batchNames = @($requiredNames[$offset..$end])
    $trxFileName = "required-tests-" + [Guid]::NewGuid().ToString("N") + ".trx"
    $filter = ($batchNames | ForEach-Object { "FullyQualifiedName~$_" }) -join "|"

    $arguments = @(
        "test", $projectPath,
        "--configuration", $Configuration,
        "--logger", "trx;LogFileName=$trxFileName",
        "--results-directory", $resultsDirectory,
        "--filter", $filter
    )

    if ($NoBuild) {
        $arguments += "--no-build"
    }

    Write-Host "Running required test batch $([int]($offset / $batchSize) + 1): groups $($offset + 1)-$($end + 1) of $($requiredNames.Count)."
    & dotnet @arguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet test failed with exit code $LASTEXITCODE."
    }

    $trxPath = Join-Path $resultsDirectory $trxFileName
    if (-not (Test-Path -LiteralPath $trxPath)) {
        throw "dotnet test did not produce the expected TRX file: $trxPath"
    }

    $executed += Read-ExecutedTestsFromTrx -TrxPath $trxPath
}

if ($executed.Count -eq 0) {
    throw "The required test filter matched zero executed tests."
}

$missing = @()
$belowMinimum = @()
foreach ($requiredName in $requiredNames) {
    $matches = @($executed | Where-Object {
        $_.FullyQualifiedName.IndexOf($requiredName, [StringComparison]::Ordinal) -ge 0 -or
        $_.DisplayName.IndexOf($requiredName, [StringComparison]::Ordinal) -ge 0
    })
    if ($matches.Count -eq 0) {
        $missing += $requiredName
        continue
    }

    $minimum = 1
    if ($MinimumExecutedTestsByGroup.ContainsKey($requiredName)) {
        $minimum = [int] $MinimumExecutedTestsByGroup[$requiredName]
    } elseif ($defaultMinimums.ContainsKey($requiredName)) {
        $minimum = [int] $defaultMinimums[$requiredName]
    }

    if ($matches.Count -lt $minimum) {
        $belowMinimum += "$requiredName expected >= $minimum, executed $($matches.Count)"
    }
}

if ($missing.Count -gt 0) {
    throw "Required test filter did not execute expected test groups: $($missing -join ', ')"
}

if ($belowMinimum.Count -gt 0) {
    throw "Required test groups executed fewer tests than expected: $($belowMinimum -join '; ')"
}

Write-Host "Required test gate passed. Executed tests: $($executed.Count). Required groups: $($requiredNames.Count)."
