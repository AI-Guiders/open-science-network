# Open Science Network (OSN)

Децентрализованная спецификация, профиль `open-science-network/v1` поверх [Open Knowledge Format (OKF)](https://github.com/AI-Guiders/open-knowledge-format) и .NET-инструментарий (`OpenScienceNetwork` + CLI `osn`) для сборки, валидации и публикации научных графов знаний.

## Доменная модель

```text
Research Bundle (OKF v0.3)
  ├── Theory        (CarrierType: Continuum | Discrete | Hybrid + тройка Хоара {P} T {Q})
  ├── Entity        (единый хаб с проекциями sort_m / sort_t)
  ├── Definition / Operator
  ├── Claim         (Axiom | Lemma | Theorem | Corollary | Prediction | Observation | Hypothesis)
  │     ├── Proof (Text | Machine | External)
  │     ├── ExperimentPlan (verifies:, study_design:, run_parameters:, falsification:)
  │     └── Proof (Computational | Empirical | Benchmark, опц. plan:)
  └── Problem       (вычислительная / учебная задача)
        ├── Statement (опц., states:)
        └── Solution  (solves:)
```

## Быстрый старт

```bash
dotnet test
dotnet run --project src/OpenScienceNetwork.Cli -- validate examples/minimal/profile.json
dotnet run --project src/OpenScienceNetwork.Cli -- build examples/minimal/profile.json
```

Конфигурация конкретного репозитория задаётся декларативно через `profile.json` (пути вывода, кэш Wikidata, маппинг префиксов исходников, правила чистоты сортов `sort_purity_guards`).

## Живые примеры

- `examples/minimal/` — самодостаточный минимальный бандл в этом репозитории.
- [Discrete Quantum Mechanics (`AI-Guiders/discrete-quantum-mechanics`)](https://github.com/AI-Guiders/discrete-quantum-mechanics) — крупный научный корпус (290+ файлов OKF, 82 утверждения в DAG, Lean 4 + критические эксперименты).
