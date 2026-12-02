// Stage 380 trace comparison and gates. A trace is the fixture's stdout: one
// JSON object per line (Fixtures/Shared/TraceLog.cs).
//
// Comparison rules (decision 0115):
// - Paint lines are excluded from the ordered comparison. Their count and clip
//   depend on invalidation and compositor timing on both sides; the "paints"
//   gate requires at least one form Paint instead.
// - "seq" is dropped (it is implied by order), as are the Paint "clip" and the
//   Main event's "runtime" and "os" fields, which name the platform.
// - Every other field (target, client size, focus, layout bounds, text, key and
//   mouse data, DPI and font) must match exactly, in order.

export const ignoredFields = new Set(["seq", "clip", "runtime", "os"]);

export function parseTrace(text) {
    return text.split(/\r?\n/).filter(line => line.trim() !== "").map((line, index) => {
        try { return JSON.parse(line); }
        catch (error) { throw Error(`Trace line ${index + 1} is not JSON: ${line}`, { cause: error }); }
    });
}

export function comparable(events) {
    return events.filter(event => event.event !== "Paint").map(event =>
        Object.fromEntries(Object.entries(event).filter(([key]) => !ignoredFields.has(key))));
}

/** First divergence between a reference and an observed trace, or null when they match. */
export function firstDivergence(reference, observed) {
    const expected = comparable(reference), actual = comparable(observed);
    for (let index = 0; index < Math.max(expected.length, actual.length); index++) {
        const want = expected[index], got = actual[index];
        if (JSON.stringify(want) !== JSON.stringify(got))
            return { index, expected: want ?? "end of trace", actual: got ?? "end of trace",
                expectedSeq: reference.filter(e => e.event !== "Paint")[index]?.seq,
                actualSeq: observed.filter(e => e.event !== "Paint")[index]?.seq };
    }
    return null;
}

/**
 * Gate states, in order. A gate is "passed", "failed" (reached but wrong) or
 * "not reached" (an earlier gate stopped the run). The browser launcher's
 * terminal state decides "compiles"; the trace decides the rest.
 */
export const gateNames = ["compiles", "run", "window", "paints", "trace"];

export function gates({ compiled, trace, reference }) {
    const result = {};
    let reached = true;
    const set = (name, passed) => {
        result[name] = !reached ? "not reached" : passed ? "passed" : "failed";
        reached = reached && passed;
    };
    set("compiles", compiled);
    set("run", trace.some(event => event.event === "Run"));
    set("window", trace.some(event => event.event === "HandleCreated" && event.target === "form"));
    set("paints", trace.some(event => event.event === "Paint" && event.target === "form"));
    const divergence = reached && reference ? firstDivergence(reference, trace) : null;
    set("trace", Boolean(reference) && divergence === null);
    return { gates: result, divergence };
}

export function describeDivergence(divergence) {
    if (!divergence) return "traces match";
    const show = value => typeof value === "string" ? value : JSON.stringify(value);
    return `first divergence at comparable event ${divergence.index}: expected ${show(divergence.expected)}, observed ${show(divergence.actual)}`;
}
