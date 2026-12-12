// @vitest-environment jsdom
import { cleanup, render, screen, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { navFor } from "@/lib/auth/routes";
import { NavLinks } from "./nav-links";

const pathname = vi.hoisted(() => ({ current: "/" }));
vi.mock("next/navigation", () => ({ usePathname: () => pathname.current }));

afterEach(cleanup);

describe("NavLinks", () => {
  it("marks the current section, including its sub-pages", () => {
    pathname.current = "/documents/0193";
    render(<NavLinks items={navFor("viewer")} />);

    expect(screen.getByRole("link", { name: "Documents" }).getAttribute("aria-current")).toBe("page");
    expect(screen.getByRole("link", { name: "Dashboard" }).hasAttribute("aria-current")).toBe(false);
  });

  it("marks the dashboard only on the exact root path", () => {
    pathname.current = "/";
    render(<NavLinks items={navFor("viewer")} />);

    expect(screen.getByRole("link", { name: "Dashboard" }).getAttribute("aria-current")).toBe("page");
    expect(screen.getByRole("link", { name: "Search" }).hasAttribute("aria-current")).toBe(false);
  });

  it("shows the admin group to admins only", () => {
    pathname.current = "/";
    const { container, rerender } = render(<NavLinks items={navFor("viewer")} />);
    expect(screen.queryByText("Admin")).toBeNull();
    expect(screen.queryByRole("link", { name: "Crawls" })).toBeNull();

    rerender(<NavLinks items={navFor("admin")} />);
    const adminGroup = screen.getByText("Admin").parentElement!;
    expect(within(adminGroup).getAllByRole("link").map((a) => a.textContent)).toEqual(["Crawls", "Dead letters"]);
    expect(container.querySelectorAll("a")).toHaveLength(6);
  });
});
