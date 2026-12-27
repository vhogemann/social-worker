import React from "react";
import { describe, it, expect, beforeEach } from "vitest";
import { render, screen, fireEvent } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { AppLayout } from "./AppLayout";
import { ColorModeProvider } from "../../theme/ColorModeContext";

describe("AppLayout", () => {
  beforeEach(() => {
    localStorage.clear();
  });

  it("renders child content and navigation shell", () => {
    render(
      <ColorModeProvider>
        <MemoryRouter initialEntries={["/"]}>
          <AppLayout>
            <div data-testid="test-content">Workspace Content</div>
          </AppLayout>
        </MemoryRouter>
      </ColorModeProvider>
    );

    expect(screen.getByTestId("test-content")).toHaveTextContent("Workspace Content");
    expect(screen.getByText("social-worker")).toBeInTheDocument();
  });

  it("persists collapsed sidebar state in localStorage", () => {
    render(
      <ColorModeProvider>
        <MemoryRouter initialEntries={["/"]}>
          <AppLayout>
            <div>Workspace Content</div>
          </AppLayout>
        </MemoryRouter>
      </ColorModeProvider>
    );

    const collapseBtn = screen.getByLabelText("Collapse sidebar");
    fireEvent.click(collapseBtn);
    expect(localStorage.getItem("social-worker-sidebar-collapsed")).toBe("true");
  });

  it("renders full-bleed studio shell without sidebar or top bar on /videos/:id", () => {
    render(
      <ColorModeProvider>
        <MemoryRouter initialEntries={["/videos/proj-123"]}>
          <AppLayout>
            <div data-testid="studio-child">Studio</div>
          </AppLayout>
        </MemoryRouter>
      </ColorModeProvider>
    );

    expect(screen.getByTestId("fullbleed-studio-shell")).toBeInTheDocument();
    expect(screen.getByTestId("studio-child")).toHaveTextContent("Studio");
    expect(screen.queryByText("social-worker")).not.toBeInTheDocument();
    expect(screen.queryByLabelText("Collapse sidebar")).not.toBeInTheDocument();
  });

  it("keeps standard shell on /videos and /videos/new", () => {
    const { unmount } = render(
      <ColorModeProvider>
        <MemoryRouter initialEntries={["/videos"]}>
          <AppLayout>
            <div data-testid="list-child">List</div>
          </AppLayout>
        </MemoryRouter>
      </ColorModeProvider>
    );

    expect(screen.queryByTestId("fullbleed-studio-shell")).not.toBeInTheDocument();
    expect(screen.getByText("social-worker")).toBeInTheDocument();
    unmount();

    render(
      <ColorModeProvider>
        <MemoryRouter initialEntries={["/videos/new"]}>
          <AppLayout>
            <div data-testid="new-child">New</div>
          </AppLayout>
        </MemoryRouter>
      </ColorModeProvider>
    );

    expect(screen.queryByTestId("fullbleed-studio-shell")).not.toBeInTheDocument();
    expect(screen.getByText("social-worker")).toBeInTheDocument();
  });
});
