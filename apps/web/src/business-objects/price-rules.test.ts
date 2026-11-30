import { describe, expect, it } from "vitest";
import { addOnKey, fieldKind, formValuesToRules, mapServiceErrors, priceInput, rulesToFormValues, type InputField, type PriceRules } from "./price-rules";
import { buildScopeInputs, mapPreviewErrors, previewInput } from "./scope-inputs";

const field = (key: string, type: string, extra: Partial<InputField> = {}): InputField => ({ key, label: key, type, required: true, ...extra });

const fields: InputField[] = [
  field("bedrooms", "integer", { min: 0, max: 10 }),
  field("squareMeters", "decimal"),
  field("cleaningType", "choice", { options: [{ value: "standard", label: "Standard" }, { value: "deep", label: "Deep clean" }] }),
  field("hasPets", "boolean"),
  field("notes", "text"),
];

describe("fieldKind", () => {
  it("groups schema types by how they can change a price", () => {
    expect(fields.map(fieldKind)).toEqual(["number", "number", "choice", "flag", "text"]);
  });
});

describe("addOnKey", () => {
  it("derives a stable key from the label", () => {
    expect(addOnKey("Inside oven")).toBe("inside-oven");
    expect(addOnKey("  Windows (inside & out)  ")).toBe("windows-inside-out");
    expect(addOnKey("Inside oven")).toBe(addOnKey("inside OVEN"));
  });

  it("avoids keys already in use and never returns an empty or over-long key", () => {
    expect(addOnKey("Inside oven", new Set(["inside-oven", "inside-oven-2"]))).toBe("inside-oven-3");
    expect(addOnKey("!!!")).toBe("add-on");
    expect(addOnKey("x".repeat(80), new Set(["x".repeat(36)])).length).toBeLessThanOrEqual(40);
  });
});

describe("formValuesToRules", () => {
  it("builds rules in schema order with exact cents", () => {
    const { rules, errors, addOnRows } = formValuesToRules(
      {
        [priceInput.base]: "60",
        [priceInput.minimum]: "75.50",
        [priceInput.flag("hasPets")]: "19.99",
        [priceInput.option("cleaningType", "deep")]: "40",
        [priceInput.option("cleaningType", "standard")]: "",
        [priceInput.unit("bedrooms")]: "10",
        [priceInput.addOnRows]: "a,b,c",
        [priceInput.addOnLabel("a")]: "Inside oven",
        [priceInput.addOnPrice("a")]: "25",
        [priceInput.addOnLabel("c")]: "Inside oven",
        [priceInput.addOnPrice("c")]: "0.29",
      },
      fields,
      "USD",
    );
    expect(errors).toEqual({});
    expect(rules).toEqual({
      currency: "USD",
      baseAmount: 6000,
      minimumAmount: 7550,
      adjustments: [
        { field: "bedrooms", kind: "perUnit", amount: 1000 },
        { field: "cleaningType", kind: "option", optionAmounts: { deep: 4000 } },
        { field: "hasPets", kind: "flag", amount: 1999 },
      ],
      addOns: [
        { key: "inside-oven", label: "Inside oven", amount: 2500 },
        { key: "inside-oven-2", label: "Inside oven", amount: 29 },
      ],
    });
    // The blank row "b" is skipped, so the second add-on belongs to row "c".
    expect(addOnRows).toEqual(["a", "c"]);
  });

  it("leaves out blank and zero prices and omits a blank minimum", () => {
    const { rules, errors } = formValuesToRules(
      { [priceInput.base]: "0", [priceInput.unit("bedrooms")]: "0", [priceInput.option("cleaningType", "deep")]: "0.00", [priceInput.flag("hasPets")]: " " },
      fields,
      "USD",
    );
    expect(errors).toEqual({});
    expect(rules).toEqual({ currency: "USD", baseAmount: 0, adjustments: [], addOns: [] });
  });

  it("allows a discount on a choice but not elsewhere", () => {
    const { rules, errors } = formValuesToRules(
      { [priceInput.base]: "50", [priceInput.option("cleaningType", "standard")]: "-5", [priceInput.unit("bedrooms")]: "-1", [priceInput.minimum]: "-1" },
      fields,
      "USD",
    );
    expect(rules.adjustments).toEqual([{ field: "cleaningType", kind: "option", optionAmounts: { standard: -500 } }]);
    expect(Object.keys(errors).sort()).toEqual([priceInput.minimum, priceInput.unit("bedrooms")].sort());
  });

  it("reports unreadable prices and incomplete add-ons next to their inputs", () => {
    const { errors } = formValuesToRules(
      {
        [priceInput.base]: "",
        [priceInput.flag("hasPets")]: "ten",
        [priceInput.addOnRows]: "0,1",
        [priceInput.addOnLabel("0")]: "",
        [priceInput.addOnPrice("0")]: "5",
        [priceInput.addOnLabel("1")]: "Fridge",
        [priceInput.addOnPrice("1")]: "",
      },
      fields,
      "USD",
    );
    expect(Object.keys(errors).sort()).toEqual(
      [priceInput.base, priceInput.flag("hasPets"), priceInput.addOnLabel("0"), priceInput.addOnPrice("1")].sort(),
    );
  });

  it("keeps a saved add-on key when the label is reworded", () => {
    const { rules } = formValuesToRules(
      {
        [priceInput.base]: "10",
        [priceInput.addOnRows]: "0,1",
        [priceInput.addOnKey("0")]: "oven",
        [priceInput.addOnLabel("0")]: "Oven, inside and out",
        [priceInput.addOnPrice("0")]: "25",
        [priceInput.addOnLabel("1")]: "Oven",
        [priceInput.addOnPrice("1")]: "5",
      },
      fields,
      "USD",
    );
    expect(rules.addOns?.map((addOn) => addOn.key)).toEqual(["oven", "oven-2"]);
  });
});

describe("rulesToFormValues", () => {
  const saved: PriceRules = {
    currency: "USD",
    baseAmount: 6000,
    minimumAmount: 7000,
    adjustments: [
      { field: "bedrooms", kind: "perUnit", amount: 1000, includedUnits: 1 },
      { field: "cleaningType", kind: "option", optionAmounts: { deep: 4000, standard: -250 } },
      { field: "hasPets", kind: "flag", amount: 1500 },
    ],
    addOns: [
      { key: "oven", label: "Inside oven", amount: 2500 },
      { key: "fridge", label: "Inside fridge", amount: 2000 },
    ],
  };

  it("shows saved rules as dollars", () => {
    const { values, addOnRows } = rulesToFormValues(saved, fields);
    expect(values[priceInput.base]).toBe("60.00");
    expect(values[priceInput.minimum]).toBe("70.00");
    expect(values[priceInput.unit("bedrooms")]).toBe("10.00");
    expect(values[priceInput.option("cleaningType", "standard")]).toBe("-2.50");
    expect(values[priceInput.flag("hasPets")]).toBe("15.00");
    expect(addOnRows).toEqual(["0", "1"]);
    expect(values[priceInput.addOnLabel("1")]).toBe("Inside fridge");
  });

  it("round-trips without changing the rules, including values the editor does not show", () => {
    const { values } = rulesToFormValues(saved, fields);
    expect(formValuesToRules(values, fields, "USD").rules).toEqual(saved);
  });

  it("gives an empty form when nothing is saved and ignores fields no longer in the schema", () => {
    expect(rulesToFormValues(null, fields)).toEqual({ values: {}, addOnRows: [] });
    const { values } = rulesToFormValues({ currency: "USD", baseAmount: 100, adjustments: [{ field: "garage", kind: "flag", amount: 500 }] }, fields);
    expect(values[priceInput.flag("garage")]).toBeUndefined();
  });
});

describe("mapServiceErrors", () => {
  const sent = formValuesToRules(
    {
      [priceInput.base]: "60",
      [priceInput.unit("bedrooms")]: "10",
      [priceInput.option("cleaningType", "deep")]: "40",
      [priceInput.flag("hasPets")]: "5",
      [priceInput.addOnRows]: "x,y",
      [priceInput.addOnLabel("y")]: "Oven",
      [priceInput.addOnPrice("y")]: "25",
    },
    fields,
    "USD",
  );

  it("puts each API path on the matching input", () => {
    const { fieldErrors, summary } = mapServiceErrors(
      {
        name: ["Required."],
        durationMinutes: ["Too short."],
        "priceRules.baseAmount": ["Out of range."],
        "priceRules.adjustments[0].amount": ["Bad unit price."],
        "priceRules.adjustments[1].optionAmounts.deep": ["Bad option."],
        "priceRules.adjustments[2].amount": ["Bad surcharge."],
        "priceRules.addOns[0].label": ["Too long."],
        "priceRules.addOns[0].amount": ["Bad add-on price."],
      },
      sent,
    );
    expect(summary).toEqual([]);
    expect(fieldErrors).toEqual({
      name: ["Required."],
      durationMinutes: ["Too short."],
      [priceInput.base]: ["Out of range."],
      [priceInput.unit("bedrooms")]: ["Bad unit price."],
      [priceInput.option("cleaningType", "deep")]: ["Bad option."],
      [priceInput.flag("hasPets")]: ["Bad surcharge."],
      [priceInput.addOnLabel("y")]: ["Too long."],
      [priceInput.addOnPrice("y")]: ["Bad add-on price."],
    });
  });

  it("lists what it cannot place in the summary", () => {
    const { fieldErrors, summary } = mapServiceErrors(
      { "priceRules.currency": ["Must be USD."], "priceRules.adjustments[9].amount": ["Orphan."], categoryId: ["Not accepting services."], priceRules: ["Not allowed."] },
      sent,
    );
    expect(fieldErrors).toEqual({});
    expect(summary).toEqual(["Must be USD.", "Orphan.", "Not accepting services.", "Not allowed."]);
    expect(mapServiceErrors({ "priceRules.addOns[0].amount": ["x"] }, null).summary).toEqual(["x"]);
  });
});

describe("price preview inputs", () => {
  it("converts answers by field type and leaves blanks out", () => {
    const { inputs, errors } = buildScopeInputs(fields, {
      [previewInput.field("bedrooms")]: "2",
      [previewInput.field("squareMeters")]: "82.5",
      [previewInput.field("cleaningType")]: "deep",
      [previewInput.field("hasPets")]: "on",
      [previewInput.field("notes")]: "",
    });
    expect(errors).toEqual({});
    expect(inputs).toEqual({ bedrooms: 2, squareMeters: 82.5, cleaningType: "deep", hasPets: true });
  });

  it("treats an unticked box as no and flags numbers it cannot read", () => {
    const { inputs, errors } = buildScopeInputs(fields, { [previewInput.field("bedrooms")]: "2.5", [previewInput.field("squareMeters")]: "big" });
    expect(inputs).toEqual({ hasPets: false });
    expect(errors).toEqual({ [previewInput.field("bedrooms")]: ["Enter a whole number."], [previewInput.field("squareMeters")]: ["Enter a number."] });
  });

  it("maps API input errors back to the preview form", () => {
    expect(mapPreviewErrors({ "inputs.bedrooms": ["Too many."], addOns: ["Unknown add-on."] })).toEqual({
      fieldErrors: { [previewInput.field("bedrooms")]: ["Too many."] },
      summary: ["Unknown add-on."],
    });
  });
});
