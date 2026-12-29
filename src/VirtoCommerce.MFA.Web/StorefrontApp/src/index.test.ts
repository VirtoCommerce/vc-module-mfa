import { beforeEach, describe, expect, it, vi } from "vitest";
import { init } from "./index";

const checkPermissions = vi.hoisted(() => vi.fn<(...permissions: string[]) => boolean>());
const register = vi.hoisted(() =>
  vi.fn<(category: string, name: string, entry: { props: { scope: string }; condition?: () => boolean }) => void>(),
);

vi.mock("@vc-frontend/core", async (importOriginal) => ({
  ...(await importOriginal<Record<string, unknown>>()),
  globals: { i18n: { global: { locale: "en", getLocaleMessage: () => ({}), setLocaleMessage: vi.fn() } } },
  useExtensionRegistry: () => ({ register }),
  useUser: () => ({ checkPermissions }),
}));

function registeredIn(category: string) {
  return register.mock.calls.filter(([name]) => name === category).map(([, , entry]) => entry);
}

describe("init", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    init();
  });

  it("shows the personal setting on the account Security page to every signed-in user", () => {
    const entries = registeredIn("accountSecurity");

    expect(entries).toHaveLength(1);
    expect(entries[0].props).toEqual({ scope: "user" });
    expect(entries[0].condition).toBeUndefined();
  });

  it.each([true, false])("shows the company setting only with the permission to manage it (%s)", (allowed) => {
    checkPermissions.mockReturnValue(allowed);

    const entries = registeredIn("companyInfo");

    expect(entries).toHaveLength(1);
    expect(entries[0].props).toEqual({ scope: "organization" });
    expect(entries[0].condition?.()).toBe(allowed);
    expect(checkPermissions).toHaveBeenCalledWith("xapi:my_organization:mfa:manage");
  });
});
