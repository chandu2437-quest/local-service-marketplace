import { cleanup, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import { CheckboxField, ErrorSummary, RadioGroupField, SelectField, TextAreaField, TextField } from "./form";
import { Price, StartingPrice } from "./price";
import { LoadingRegion, Skeleton } from "./skeleton";
import { EmptyState, ErrorState } from "./states";
import { StatusBadge } from "./status-badge";

afterEach(cleanup);

describe("StatusBadge", () => {
  it("shows a readable label for multi-word statuses", () => {
    render(<StatusBadge status="PendingReview" />);
    expect(screen.getByText("Pending review")).toBeDefined();
  });

  it("falls back to the raw status when unknown", () => {
    render(<StatusBadge status="Archived" />);
    expect(screen.getByText("Archived")).toBeDefined();
  });
});

describe("state components", () => {
  it("announces errors to assistive technology", () => {
    render(<ErrorState title="We couldn't load services" />);
    expect(screen.getByRole("alert").textContent).toContain("We couldn't load services");
  });

  it("renders an empty state with its next step", () => {
    render(<EmptyState title="Nothing here" action={<button type="button">Go home</button>} />);
    expect(screen.getByRole("heading", { name: "Nothing here" })).toBeDefined();
    expect(screen.getByRole("button", { name: "Go home" })).toBeDefined();
  });

  it("announces loading once and hides skeleton blocks", () => {
    const { container } = render(
      <LoadingRegion label="Loading services">
        <Skeleton />
      </LoadingRegion>,
    );
    expect(screen.getByRole("status").textContent).toBe("Loading services");
    expect(container.querySelector("[aria-hidden='true']")).not.toBeNull();
  });
});

describe("Price", () => {
  it("shows cents as money", () => {
    render(<Price amount={7000} currency="USD" />);
    expect(screen.getByText("$70.00")).toBeDefined();
  });

  it("shows a starting price, or says a quote is needed", () => {
    const { container, rerender } = render(<StartingPrice amount={7550} currency="USD" requiresQuote={false} />);
    expect(container.textContent).toBe("from $75.50");
    rerender(<StartingPrice amount={null} currency="USD" requiresQuote />);
    expect(container.textContent).toBe("Quote required");
  });
});

describe("form fields", () => {
  it("links the label, hint and error to the input", () => {
    render(<TextField label="ZIP code" name="postalCode" hint="Five digits." errors={["Unknown ZIP code."]} />);
    const input = screen.getByLabelText("ZIP code");
    expect(input.getAttribute("aria-invalid")).toBe("true");
    const described = input.getAttribute("aria-describedby")!.split(" ").map((id) => document.getElementById(id)?.textContent);
    expect(described).toEqual(["Unknown ZIP code.", "Five digits."]);
  });

  it("gives two fields with the same name different ids, so each label finds its own input", () => {
    render(
      <>
        <TextField label="First" name="same" />
        <TextField label="Second" name="same" />
      </>,
    );
    expect(screen.getByLabelText("First")).not.toBe(screen.getByLabelText("Second"));
  });

  it("labels text areas, selects, checkboxes and radio groups", () => {
    render(
      <>
        <TextAreaField label="About" name="about" errors={["Too long."]} />
        <SelectField label="Time zone" name="tz" options={[{ value: "a", label: "Zone A" }]} placeholder="Choose one" />
        <CheckboxField label="Inside oven" name="addOn" value="oven" />
        <RadioGroupField legend="Kind" name="kind" options={[{ value: "solo", label: "Individual", description: "Works alone." }]} errors={["Choose one."]} />
      </>,
    );
    expect(screen.getByLabelText("About").getAttribute("aria-invalid")).toBe("true");
    expect(screen.getByRole("combobox", { name: "Time zone" }).querySelectorAll("option")).toHaveLength(2);
    expect(screen.getByRole("checkbox", { name: "Inside oven" })).toBeDefined();
    expect(screen.getByRole("radio", { name: /Individual/ })).toBeDefined();
    expect(screen.getByRole("group", { name: "Kind" }).textContent).toContain("Choose one.");
  });

  it("lists problems that belong to no single field", () => {
    render(<ErrorSummary messages={["Must be USD."]} />);
    expect(screen.getByRole("alert").textContent).toContain("Must be USD.");
  });
});
