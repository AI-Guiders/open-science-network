using OpenKnowledgeFormat;

namespace OpenScienceNetwork;

public static class OsnBundleProfile
{
    public static KnowledgeProfile CreateV1() => new(
        "open-science-network/v1",
        extensionKeys:
        [
            "okf_version", "osn_profile", "osn_kind", "code_ref",
            "formula_id", "hoare_pre", "hoare_post", "depends_on", "verified_by",
            "falsification", "source_url", "experiment_ref", "completeness", "open_questions",
            "plan", "verifies", "study_design", "equipment", "uncertainty", "dataset", "seed", "run_parameters",
            "language", "domain", "wikidata", "signature", "sort", "entity", "sort_m", "sort_t",
            "proves", "states", "solves", "kind", "verifier", "prover", "file", "theorem", "citation", "url",
            "authors", "venue", "date", "sections", "abstract", "acknowledgments", "abbr"
        ]);
}
