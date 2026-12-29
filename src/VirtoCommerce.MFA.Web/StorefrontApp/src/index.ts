import "./styles.css";
import { useExtensionRegistry, useUser } from "@vc-frontend/core";
import { defineAsyncComponent } from "vue";
import { MFA_PERMISSIONS } from "./constants";
import { loadLocales } from "./i18n";

const MfaSettingsWidget = defineAsyncComponent(() => import("./components/mfa-settings-widget.vue"));

export function init(): void {
  loadLocales();

  const { register } = useExtensionRegistry();
  const { checkPermissions } = useUser();

  register("accountSecurity", "mfa-settings", {
    component: MfaSettingsWidget,
    props: { scope: "user" },
  });

  register("companyInfo", "mfa-settings", {
    component: MfaSettingsWidget,
    props: { scope: "organization" },
    condition: () => checkPermissions(MFA_PERMISSIONS.manageOrganizationMfa),
  });
}
