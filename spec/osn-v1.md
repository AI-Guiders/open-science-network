# Спецификация профиля `open-science-network/v1`

## 1. Типы документов (концепты OKF)

| `type:` (OKF) | Роль (`osn_kind:`) | Основные связи |
|---|---|---|
| `Theory` | `Theory` | `depends_on:`, `hoare_pre:`, `hoare_post:` |
| `Entity` | `Entity` (`kind: Equation \| Constant \| Field \| Invariant \| Object`) | `kind:`, `sort_m:`, `sort_t:`, `wikidata:` |
| `Definition` | `Definition` | `depends_on:`, `entity:`, `sort:`, `wikidata:` |
| `Operator` | `Operator` | `depends_on:`, `signature:`, `sort:` |
| `Claim` | `Axiom \| Lemma \| Theorem \| Corollary \| Prediction \| Observation \| Hypothesis` | `depends_on:` (образует ациклический граф `Claim Graph`) |
| `Proof` | `Proof` (`kind: Text \| Machine \| External \| Computational \| Empirical \| Benchmark`) | `proves:`, `kind:`, `plan:`, `falsification:`, `file:`, `theorem:`, `citation:`, `url:`, `seed:`, `run_parameters:`, `study_design:`, `equipment:`, `uncertainty:`, `dataset:` |
| `ExperimentPlan` | `ExperimentPlan` | `verifies:`, `study_design:`, `equipment:`, `run_parameters:`, `falsification:` |
| `Problem` | `Problem` | `depends_on:` |
| `Statement` | `Statement` | `states:` |
| `Solution` | `Solution` | `solves:`, `kind:`, `file:` |
| `Publication` | `Publication` | `authors:`, `venue:`, `date:`, `abstract:`, `sections:` (`heading`, `intro`, `nodes`, `outro`, `include_proofs`), `acknowledgments:` |
| `Note` | `Observation \| Note` | `depends_on:` (эпизоды дневника исследования) |

## 2. Декларативный профиль `profile.json`

Конфигурация конкретного репозитория не зашивается в код, а задаётся в `profile.json`:

- `research_dir` — корень OKF-бандла;
- `outputs` — список целей генерации портала `{ "dir": "...", "lang": "ru|en" }`;
- `wikidata_cache` — опциональный путь к локальному кэшу Wikidata;
- `default_file_base`, `default_label`, `file_prefix_mappings` — разрешение относительных путей `file:` в ссылки на исходники;
- `sort_purity_guards` — правила запрета зависимостей между сортами (например, `M` не может зависеть от `T` и `M->T`).
