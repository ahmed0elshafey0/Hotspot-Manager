// SPDX-License-Identifier: LGPL-3.0-or-later
// Only validated public host names cross this pipe. Never receive client IDs,
// URLs, session data, packet payloads or secrets.
#include <stdio.h>
#include <string.h>
#include <ndpi_api.h>

int main(void) {
    struct ndpi_detection_module_struct *ctx = ndpi_init_detection_module(NULL);
    if (!ctx || ndpi_finalize_initialization(ctx) != 0) return 2;
    puts("ready");
    fflush(stdout);
    char name[256];
    while (fgets(name, sizeof(name), stdin)) {
        name[strcspn(name, "\r\n")] = 0;
        ndpi_protocol_match_result result = {0};
        int id = ndpi_match_string_subprotocol(ctx, name, (unsigned)strlen(name), &result);
        puts(id == NDPI_PROTOCOL_TIKTOK ? "tiktok" : "other");
        fflush(stdout);
    }
    ndpi_exit_detection_module(ctx);
    return 0;
}
