// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { guideSeenKey } from "@/lib/guides";
import { PageGuide } from "./page-guide";

// jsdom has neither; the guide calls both when it points at an element.
beforeEach(() => {
  Element.prototype.scrollIntoView = vi.fn();
  window.matchMedia = vi.fn(() => ({ matches: false }) as unknown as MediaQueryList);
});
afterEach(() => {
  cleanup();
  localStorage.clear();
});

/** The crawls page as far as its guide sees it: the filter is there; the table only when `withTable`. */
function renderCrawls(withTable = true) {
  return render(
    <>
      <PageGuide guide="crawls" heading={<h1>Crawls</h1>} />
      <form data-guide="crawls-filter" aria-label="Filter crawls" />
      {withTable && <div data-guide="crawls-table">table</div>}
    </>,
  );
}

const card = () => screen.queryByRole("region", { name: "How to use this page" });

describe("PageGuide", () => {
  it("opens by itself on a first visit, and Got it is remembered", () => {
    renderCrawls();
    expect(card()).not.toBeNull();
    expect(screen.getByRole("button", { name: "Guide" }).getAttribute("aria-expanded")).toBe("true");

    fireEvent.click(screen.getByRole("button", { name: "Got it" }));
    expect(card()).toBeNull();
    expect(localStorage.getItem(guideSeenKey("crawls"))).toBe("1");

    cleanup();
    renderCrawls();
    expect(card()).toBeNull();
  });

  it("stays closed once seen, and the Guide button opens it again", () => {
    localStorage.setItem(guideSeenKey("crawls"), "1");
    renderCrawls();
    expect(card()).toBeNull();

    fireEvent.click(screen.getByRole("button", { name: "Guide" }));
    expect(card()).not.toBeNull();
  });

  it("Show me outlines the step's element and scrolls to it; the next step moves the outline", () => {
    renderCrawls();
    const filter = screen.getByRole("form", { name: "Filter crawls" });
    const table = screen.getByText("table");

    fireEvent.click(screen.getByRole("button", { name: "Show me: Filter the list" }));
    expect(filter.hasAttribute("data-guide-active")).toBe(true);
    expect(filter.scrollIntoView).toHaveBeenCalled();

    fireEvent.click(screen.getByRole("button", { name: "Show me: Open a crawl" }));
    expect(filter.hasAttribute("data-guide-active")).toBe(false);
    expect(table.hasAttribute("data-guide-active")).toBe(true);

    fireEvent.click(screen.getByRole("button", { name: "Got it" }));
    expect(table.hasAttribute("data-guide-active")).toBe(false);
  });

  it("on a phone, tapping a step's title opens its text and outlines its element; tapping again closes both", () => {
    renderCrawls();
    const title = screen.getByRole("button", { name: "Filter the list" });
    const text = screen.getByText("Pick a site or a status, then select Filter.");
    const filter = screen.getByRole("form", { name: "Filter crawls" });
    expect(text.className).toContain("hidden sm:block");

    fireEvent.click(title);
    expect(title.getAttribute("aria-expanded")).toBe("true");
    expect(text.className).not.toContain("hidden");
    expect(filter.hasAttribute("data-guide-active")).toBe(true);

    fireEvent.click(title);
    expect(title.getAttribute("aria-expanded")).toBe("false");
    expect(text.className).toContain("hidden sm:block");
    expect(filter.hasAttribute("data-guide-active")).toBe(false);
  });

  it("leaves out a step whose element isn't on the page, and adds it when the element appears", async () => {
    const { rerender } = renderCrawls(false);
    expect(screen.getAllByRole("listitem").map((li) => li.querySelector("p")?.textContent)).toEqual(["Filter the list"]);

    rerender(
      <>
        <PageGuide guide="crawls" heading={<h1>Crawls</h1>} />
        <form data-guide="crawls-filter" aria-label="Filter crawls" />
        <div data-guide="crawls-table">table</div>
      </>,
    );
    // The MutationObserver reports after the DOM change, in a microtask.
    await act(async () => {});
    expect(screen.getAllByRole("listitem")).toHaveLength(2);
  });

  it("keeps steps without an element: plain advice", () => {
    render(<PageGuide guide="ask" heading={<h1>Ask</h1>} />);
    expect(screen.getAllByRole("listitem").map((li) => li.querySelector("p")?.textContent)).toEqual(["Read the status", "Check the sources"]);
  });
});
