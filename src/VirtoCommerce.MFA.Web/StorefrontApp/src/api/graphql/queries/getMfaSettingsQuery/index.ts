import { globals, graphqlClient, SUPPRESS_ERROR_NOTIFICATIONS_CONTEXT } from "@vc-frontend/core";
import { GetMfaSettingsDocument } from "../../types";
import type { GetMfaSettingsQuery, GetMfaSettingsQueryVariables } from "../../types";

export async function getMfaSettings(organizationId?: string): Promise<GetMfaSettingsQuery["mfaSettings"]> {
  const { storeId } = globals;

  const { data } = await graphqlClient.query<GetMfaSettingsQuery, GetMfaSettingsQueryVariables>({
    query: GetMfaSettingsDocument,
    variables: { storeId, organizationId },
    fetchPolicy: "no-cache",
    // The widget reports a failure itself, or hides when the settings do not load
    context: SUPPRESS_ERROR_NOTIFICATIONS_CONTEXT,
  });

  return data.mfaSettings;
}
