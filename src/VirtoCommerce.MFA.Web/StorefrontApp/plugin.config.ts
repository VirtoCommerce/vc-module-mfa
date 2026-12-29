import { authenticated, definePluginManifest } from "@vc-frontend/core/manifest";

// What the storefront knows before running this plugin. It does not replace the registrations in
// src/index.ts. Reference: https://github.com/VirtoCommerce/vc-frontend/blob/dev/client-app/core/federation/declarations.md
export default definePluginManifest({
  // Both widgets are on pages of a signed-in user
  when: authenticated(),
});
