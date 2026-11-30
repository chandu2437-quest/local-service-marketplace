import { cleanup, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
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
