---
type: ExperimentPlan
title: "Plan 01: Exhaustive check on [-1000, 1000]"
description: "Pre-registered computational sweep for consecutive square differences."
status: stable
tags: [experiment-plan, example, osn]
domain: foundations
sort: M
osn_kind: ExperimentPlan
verifies: "claims/lemma-01.md"
study_design: "exhaustive_integer_sweep"
run_parameters: "n in [-1000..1000]"
falsification: "Any integer n where (n + 1)^2 - n^2 != 2n + 1."
language: en-US
---

Evaluate $(n + 1)^2 - n^2 - (2n + 1)$ over all integers $n \in [-1000, 1000]$.
