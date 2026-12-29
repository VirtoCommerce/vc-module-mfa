import { Logger } from "@vc-frontend/core";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { getMfaSettings, requestMfaChangeCode, updateMfaOrganizationMode, updateMfaUserMode } from "../api/graphql";
import { useMfaSettings } from "./useMfaSettings";
import type { MfaSettingsType } from "./useMfaSettings";

const KNOWN_KEYS = ["mfa.errors.resend_too_soon", "shared.account.sign_in_form.errors.invalid_code"];

vi.mock("vue-i18n", () => ({
  useI18n: () => ({ t: (key: string) => key, te: (key: string) => KNOWN_KEYS.includes(key) }),
}));

vi.mock("../api/graphql", () => ({
  getMfaSettings: vi.fn(),
  requestMfaChangeCode: vi.fn(),
  updateMfaOrganizationMode: vi.fn(),
  updateMfaUserMode: vi.fn(),
}));

const NOW = new Date("2026-01-01T00:00:00Z");

function settings(overrides: Partial<MfaSettingsType> = {}): MfaSettingsType {
  return {
    storeMode: "CustomerChoice",
    isRequired: false,
    requiredBy: "None",
    userMode: "Off",
    canChangeUserMode: true,
    organizationMode: "Off",
    canChangeOrganizationMode: true,
    isProviderAvailable: true,
    isLockoutEnabled: true,
    destination: "j***@example.com",
    ...overrides,
  };
}

function codeSent(twoFactorToken: string) {
  return { succeeded: true, twoFactorToken, destination: "j***@example.com", resendSecondsRemaining: 60 };
}

describe("useMfaSettings", () => {
  beforeEach(() => {
    vi.useFakeTimers({ now: NOW });
    vi.mocked(getMfaSettings).mockResolvedValue(settings());
    vi.mocked(requestMfaChangeCode).mockResolvedValue(codeSent("token-1"));
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.resetAllMocks();
  });

  it("turns the personal setting on after the code is confirmed", async () => {
    vi.mocked(updateMfaUserMode).mockResolvedValue({ succeeded: true, settings: settings({ userMode: "Enabled" }) });
    const { fetchSettings, startChange, confirm, challenge, isOn } = useMfaSettings("user");
    await fetchSettings();

    expect(await startChange(true)).toBe(true);
    expect(isOn.value).toBe(false);
    expect(challenge.value).toEqual({
      twoFactorToken: "token-1",
      destination: "j***@example.com",
      resendAvailableAt: NOW.getTime() + 60_000,
    });

    expect(await confirm("123456")).toBe(true);
    expect(updateMfaUserMode).toHaveBeenCalledWith(true, "token-1", "123456");
    expect(isOn.value).toBe(true);
    expect(challenge.value).toBeUndefined();
  });

  it("changes the organization's setting, not the user's, in the organization scope", async () => {
    vi.mocked(updateMfaOrganizationMode).mockResolvedValue({
      succeeded: true,
      settings: settings({ organizationMode: "Enabled" }),
    });
    const { startChange, confirm, isOn } = useMfaSettings("organization", "org-1");

    await startChange(true);
    await confirm("123456");

    expect(requestMfaChangeCode).toHaveBeenCalledWith("org-1");
    expect(updateMfaOrganizationMode).toHaveBeenCalledWith("org-1", true, "token-1", "123456");
    expect(updateMfaUserMode).not.toHaveBeenCalled();
    expect(isOn.value).toBe(true);
  });

  it("keeps the code form open and names the error when the code is wrong", async () => {
    vi.mocked(updateMfaUserMode).mockResolvedValue({ succeeded: false, errorCode: "invalid_code" });
    const { startChange, confirm, challenge, errors } = useMfaSettings("user");
    await startChange(true);

    expect(await confirm("000000")).toBe(false);
    expect(challenge.value?.twoFactorToken).toBe("token-1");
    expect(errors.value).toEqual([
      { code: "invalid_code", description: "shared.account.sign_in_form.errors.invalid_code" },
    ]);
  });

  it("confirms with the token of the last code after a resend", async () => {
    vi.mocked(updateMfaUserMode).mockResolvedValue({ succeeded: true, settings: settings() });
    const { startChange, requestCode, confirm } = useMfaSettings("user");
    await startChange(false);
    vi.mocked(requestMfaChangeCode).mockResolvedValue(codeSent("token-2"));

    expect(await requestCode()).toBe(true);
    await confirm("123456");

    expect(updateMfaUserMode).toHaveBeenCalledWith(false, "token-2", "123456");
  });

  it("keeps the sent code usable when a resend is refused", async () => {
    const { startChange, requestCode, challenge, errors } = useMfaSettings("user");
    await startChange(true);
    vi.mocked(requestMfaChangeCode).mockResolvedValue({ succeeded: false, errorCode: "resend_too_soon" });

    expect(await requestCode()).toBe(false);
    expect(challenge.value?.twoFactorToken).toBe("token-1");
    expect(errors.value).toEqual([{ code: "resend_too_soon", description: "mfa.errors.resend_too_soon" }]);
  });

  it("shows the general error and logs the cause when the request fails", async () => {
    const logError = vi.spyOn(Logger, "error");
    const failure = new Error("network");
    vi.mocked(requestMfaChangeCode).mockRejectedValue(failure);
    const { startChange, challenge, errors, sending } = useMfaSettings("user");

    expect(await startChange(true)).toBe(false);
    expect(challenge.value).toBeUndefined();
    expect(sending.value).toBe(false);
    expect(errors.value).toEqual([{ code: "unknown", description: "common.messages.something_went_wrong" }]);
    expect(logError).toHaveBeenCalledWith("useMfaSettings.requestCode", failure);
  });
});
