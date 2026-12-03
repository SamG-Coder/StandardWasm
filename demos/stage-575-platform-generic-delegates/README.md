# Stage 575 · Platform generic delegates

Run `npm run demo -- stage-575-platform-generic-delegates` on Windows with the .NET 10 SDK, the x86 runtime and Microsoft Edge. Build the compiler first: run `npm test`, or compile `BootstrapLibrary.dll` natively and set `STANDARDWASM_COMPILER_PATH`.

The WinForms census (#329, swarm G4) stopped at `ldftn` delegate targets and at `Invoke` of platform delegates that decision 0091 didn't cover. Only `Func` and `Action` instantiations had delegate keys. The others were read as ordinary generic classes, whose runtime `.ctor` and `Invoke` have no IL. The census sites were:
- `Predicate<T>`: CoreLib's `Task.FinishSlow` and `AddTaskContinuationComplex`, and DiagnosticSource's metrics `Include*` filters.
- `Comparison<T>`: DiagnosticSource's `Meter.Initialize` and `ActivitySource..ctor`, and CoreLib's `ManifestBuilder.CreateManifestString`.
- `EventHandler<T>`: CoreLib's `CounterGroup.OnEventSourceCommand`, and its `Invoke` in DiagnosticSource and CoreLib.
- `Action<object, EventArgs>`: WinForms' `ButtonBase.OnFrameChanged`.
- `Object.ReferenceEquals` bound to `Func<Instrument, Instrument, bool>`: DiagnosticSource's `AggregationManager`.

## Change

- **Keys for three more delegate kinds.** `DelegateShapes` has three new kinds, each keyed by its one nominal argument, so `Predicate<string>` and `Func<string, bool>` are distinct types:
  - `Predicate`1` with Invoke shape `(T) -> bool`
  - `Comparison`1` with Invoke shape `(T, T) -> int`
  - `EventHandler`1` with Invoke shape `(object, T) -> void`

  `GeneralDelegates.Member` checks each kind's own `Invoke` MemberRef signature.
- **Variance.** `Predicate<in T>` and `Comparison<in T>` are contravariant. `EventHandler<TEventArgs>` is invariant.
- **`EventArgs` arguments.** A platform generic argument may be the platform `EventArgs` reference, as in `Action<object, EventArgs>`. A delegate TypeDef may not, because CoreLib's own `EventHandler` has that shape and keeps its fixed representation.
- **Field-like events of generic delegate types.** `Interlocked.CompareExchange<EventHandler<T>>` names a generic instance. The fused exchange now accepts it when its key is the field's own key.
- **Target binding.** This follows ECMA-335 II.14.6.1. A reference-type parameter binds contravariantly and a reference-type result binds covariantly. Value types still need the identical type. The thunk already casts every argument to the target's own parameter type.

## Fixture

An ordinary net10.0 library. The x86 CLR runs it as the oracle, and Edge must return the same 9 values.

| Kernel | Shape |
| --- | --- |
| `PredicateLambdas` | cached static lambdas over `Predicate<object>` and `Predicate<string>` |
| `PredicateClosures` | a closure over captured locals and a class argument |
| `PredicateContravariance` | a `Predicate<object>` viewed as `Predicate<string>` |
| `ComparisonSort` | `Comparison<string>` and `Comparison<int>` ordering arrays |
| `GenericEventHandlers` | `event EventHandler<CommandArgs>` with two instance handlers: raised, one removed, raised again |
| `GenericEventHandlerLambda` | an `EventHandler<T>` lambda that reads the sender and the typed arguments |
| `ActionOfEventArgs` | `ButtonBase.OnFrameChanged` through `Action<object, EventArgs>` |
| `VariantTargets` | `ReferenceEquals` as `Func<Instrument, Instrument, bool>`, and a `string` method as `Func<object>` |
| `ComparisonOfStruct` | `Comparison<KeyValuePair<string, int>>` |

## Limits

- **`EventArgs` subclasses.** Passing a user `EventArgs` subclass where the platform `EventArgs` reference is declared stays a located verdict (-1), as it is for the non-generic `EventHandler`. The fixture passes `EventArgs` instances there.
- **Census delegate sites that stay diagnosed (-2):**
  - Delegate TypeDefs with byref, pointer or span parameters: Winsock's `AcceptEx`/`ConnectEx`, `SessionInfoCallback`, the `ActivityCreationOptions<T>&` samplers and `MeasurementCallback<T>`.
  - Generic delegate TypeDefs: `ConditionalWeakTable.CreateValueCallback`.
  - `SpanAction<char, ReadOnlySpan<char>>`.
  - `ldftn Action<object>::Invoke` as a delegate target.
