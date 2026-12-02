// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import type { LoginState } from "./actions";
import { LoginForm } from "./login-form";

afterEach(cleanup);

describe("LoginForm", () => {
  it("labels its fields for autofill and screen readers", () => {
    render(<LoginForm action={vi.fn()} next="/" expired={false} />);

    expect(screen.getByLabelText("Username")).toHaveProperty("autocomplete", "username");
    expect(screen.getByLabelText("Password")).toHaveProperty("autocomplete", "current-password");
    expect(screen.queryByRole("status")).toBeNull();
  });

  it("says when the session expired", () => {
    render(<LoginForm action={vi.fn()} next="/" expired />);

    expect(screen.getByRole("status").textContent).toContain("Your session expired");
  });

  it("shows the action's error, keeps the username and sends the next page", async () => {
    const action = vi.fn(async (_prev: LoginState, form: FormData): Promise<LoginState> => ({
      error: "Invalid username or password.",
      username: String(form.get("username")),
    }));
    render(<LoginForm action={action} next="/documents/42" expired={false} />);

    fireEvent.change(screen.getByLabelText("Username"), { target: { value: "admin" } });
    fireEvent.change(screen.getByLabelText("Password"), { target: { value: "wrong" } });
    await act(async () => {
      fireEvent.click(screen.getByRole("button", { name: "Sign in" }));
    });

    expect((await screen.findByRole("alert")).textContent).toBe("Invalid username or password.");
    expect(screen.getByLabelText("Username")).toHaveProperty("value", "admin");
    const sent = action.mock.calls[0]?.[1];
    expect(sent?.get("next")).toBe("/documents/42");
  });

  it("marks fields with their own errors", async () => {
    const action = vi.fn(async (): Promise<LoginState> => ({ fieldErrors: { password: "Enter your password." }, username: "admin" }));
    render(<LoginForm action={action} next="/" expired={false} />);

    await act(async () => {
      fireEvent.click(screen.getByRole("button", { name: "Sign in" }));
    });

    const password = screen.getByLabelText("Password");
    expect(password.getAttribute("aria-invalid")).toBe("true");
    expect(document.getElementById(password.getAttribute("aria-describedby") ?? "")?.textContent).toBe("Enter your password.");
  });
});
