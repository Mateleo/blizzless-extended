# TlaCs

A TLA+ toolkit written in C#, inspired by [tla-ts](https://github.com/aidenybai/tla-ts). You write the
model as a C# class. TlaCs then:

- model-checks it with a parallel explicit-state checker (safety, deadlock and liveness under WF/SF),
- transpiles it to standard `.tla` + `.cfg` files that TLC can check, and
- replays JSONL runtime traces against it.

It does not reference `Blizzless.csproj`. It is a library plus a CLI, so another test project can add a
`<ProjectReference>` to `tests/TlaCs/TlaCs.csproj` and call `TlaCli.Run(args, typeof(Program).Assembly)`.
Consumer executables should set `<ServerGarbageCollection>true</ServerGarbageCollection>` and
`<ConcurrentGarbageCollection>false</ConcurrentGarbageCollection>`, which roughly doubles parallel throughput.

## Modeling

```csharp
[TlaModel("Mutex")]
public sealed class MutexModel
{
    [TlaState] public Dictionary<Proc, Phase> Pc = [];
    [TlaState] public bool Lock;

    [TlaInit] public void Init() { Pc = new Dictionary<Proc, Phase> { [Proc.A] = Phase.Idle, [Proc.B] = Phase.Idle }; }

    [TlaAction, TlaFair(FairnessKind.Strong, PerArgument = true)]
    public bool Enter(Proc p)              // enum/bool parameters range over all values
    {
        if (Pc[p] != Phase.Waiting || Lock) return false;   // or Tla.Guard(cond)
        Pc[p] = Phase.Critical; Lock = true; return true;
    }

    [TlaInvariant] public bool MutualExclusion() => Pc.Values.Count(v => v == Phase.Critical) <= 1;
    [TlaStepInvariant] public static bool LockMonotone(MutexModel before, MutexModel after) => true;
    [TlaProperty] public static TlaTemporal NoStarvation =>
        TlaTemporal.LeadsTo<MutexModel>(m => m.Pc[Proc.A] == Phase.Waiting, m => m.Pc[Proc.A] == Phase.Critical);
}
```

- Parameter domains come from `[TlaDomain(1, 2, 3)]`, `[TlaRange(0, 3)]` or `[TlaDomainFrom(nameof(StaticMember))]`.
  Parameters of type `bool` or an enum default to all their values.
- Fairness is `[TlaFair(FairnessKind.Weak|Strong)]`. By default it applies to the action as a whole:
  `WF_vars(\E p : A(p))`. With `PerArgument = true` it applies to each argument value:
  `\A p : WF_vars(A(p))`.
- Temporal properties are `TlaTemporal.Always`, `Eventually`, `LeadsTo` and `AlwaysEventually`.
- States are compared by canonical value. Members are sorted by name, sets and maps are sorted, records
  become `[field |-> value]`, and enums become strings. The rendering uses TLC syntax.

## Checker semantics

- The checker runs BFS one level at a time. Successor generation, keys and invariant checks run in
  parallel. The merge runs in frontier order, so state ids and counterexamples are deterministic and as
  short as possible.
- It checks `[]Inv`, `[][Step]_vars` (stuttering steps are skipped), `[]P` properties and deadlock. A
  self-loop counts as enabled, as in TLC.
- For liveness, every state may stutter. Each SCC, singletons included, is a candidate cycle. A
  candidate is fair when each fairness unit is either taken inside it, or disabled at one of its states
  (WF), or disabled at all of its states (SF). When SF fails, the checker removes the states where the
  unit is enabled and splits the rest into SCCs again. Counterexamples are lassos: a stem, then
  `<- loop start` and `back to step k`, or `then stutters forever`.
- Liveness is never skipped silently. If the graph is truncated (`MaxStates`/`MaxDepth`) or liveness is
  disabled, the result carries a warning and `check` exits with code 3.

## CLI

```
dotnet run --project tests/TlaCs -c Release -- self-test [--verbose]
dotnet run --project tests/TlaCs -c Release -- check --model Mutex [--assembly X.dll] [--workers N] [--max-states N] [--no-deadlock]
dotnet run --project tests/TlaCs -c Release -- transpile --source Models/ --out specs/tla [--verify-spec]
dotnet run --project tests/TlaCs -c Release -- validate-trace --trace run.jsonl [--model Mutex] [--no-init] [--no-continuity]
```

A trace record looks like this:
`{"model":"Mutex","action":"Enter","args":{"p":"A"},"before":{...},"after":{...}}`.

- `"action":"Init"` with only `"after"` asserts that the state is an initial state.
- `"action":"*"` accepts any action.
- `"instance"` keeps interleaved objects apart.

For each record, the validator checks the Init state, continuity with the previous record, the
invariants, that the transition is legal, and the step invariants. When something diverges, it prints
`file:line:` and an expected-versus-got diff, and exits with code 1.

`tools/tla-check.sh` runs the self-test and `tests/FormalProofs` (if present). When `$TLA2TOOLS_JAR` is
set, it also runs TLC (with `-deadlock`) on every `specs/tla/*.tla` that has a matching `.cfg`.

## What the transpiler accepts

The transpiler works on syntax only. It accepts:

- **State fields:** `int`, `bool`, `string`, enums, `HashSet`, `List`, arrays and `Dictionary`.
- **Statements:** assignments (`=`, `+=`, `++`, `map[k] = v`, `list[i] = v`), `Add`, `Remove` and
  `Clear`, locals, `if`/`else`, `return true/false/expr`, and `Tla.Guard`.
- **Expressions:** arithmetic, logic, comparisons, `?:`, `Contains`, `ContainsKey`, `Count`, `Any`,
  `All`, `Where`, `Select`, `.Keys` and `.Values`, `Math.Min`, `Math.Max` and `Math.Abs`, and inlined
  helper methods without attributes.

Anything else, such as loops or `switch`, fails with `file:line` instead of producing a wrong spec. A
few C# and TLA+ behaviors differ:

- `/` maps to `\div`, which floors. C# truncates toward zero, so results differ for negative operands.
- TLA+ has no integer overflow.
- `Dictionary.Add` on an existing key throws in C#, but becomes a plain override (`@@`) in TLA+.
