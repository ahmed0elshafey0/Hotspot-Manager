// SPDX-License-Identifier: LGPL-3.0-or-later
// One local request per line: a validated TLS hostname or a bounded
// UDP connection-opening sample. Never persist packets or names.
#include <stdio.h>
#include <string.h>
#include <time.h>
#include <ndpi_api.h>

static const char *profile(int id) {
    switch(id) {
        case NDPI_PROTOCOL_TIKTOK: return "tiktok.com";
        case NDPI_PROTOCOL_FACEBOOK: return "facebook.com";
        case NDPI_PROTOCOL_INSTAGRAM: return "instagram.com";
        case NDPI_PROTOCOL_LINKEDIN: return "linkedin.com";
        default: return "other";
    }
}

static int digit(char c) {
    if (c >= '0' && c <= '9') return c - '0';
    if (c >= 'A' && c <= 'F') return c - 'A' + 10;
    return -1;
}

static const char *classify_udp(struct ndpi_detection_module_struct *ctx, const char *hex) {
    unsigned char packet[4096];
    size_t n = strlen(hex);
    if ((n & 1) || n > sizeof(packet)*2 || n < 2*1228) return "other";
    for (size_t i = 0; i < n; i += 2) {
        int a = digit(hex[i]), b = digit(hex[i+1]);
        if (a < 0 || b < 0) return "other";
        packet[i/2] = (unsigned char)(16*a + b);
    }
    struct ndpi_flow_struct *flow = ndpi_flow_malloc(sizeof(*flow));
    if (!flow) return "other";
    memset(flow, 0, sizeof(*flow));
    ndpi_protocol result = ndpi_detection_process_packet(ctx, flow, packet,
        (unsigned short)(n/2), (u_int64_t)time(NULL)*1000, NULL);
    // Only use the library's application classification with host evidence.
    const char *answer = "other";
    if (flow->host_server_name[0]) {
        answer = profile(result.proto.app_protocol);
        if (!strcmp(answer, "other")) {
            ndpi_protocol_match_result match = {0};
            flow->host_server_name[sizeof(flow->host_server_name)-1] = 0;
            answer = profile(ndpi_match_string_subprotocol(ctx, flow->host_server_name,
                (unsigned)strlen(flow->host_server_name), &match));
        }
    }
    // Bound and validate the optional domain before writing a single line to the private pipe.
    static char domain[300];
    if (flow->host_server_name[0]) {
        flow->host_server_name[sizeof(flow->host_server_name)-1] = 0;
        const char *name = (const char *)flow->host_server_name;
        size_t len = strlen(name);
        if (len <= 253 && len == strspn(name, "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789.-")) {
            snprintf(domain, sizeof(domain), "%s:%s", answer, name);
            answer = domain;
        }
    }
    ndpi_free_flow(flow);
    return answer;
}

int main(void) {
    struct ndpi_detection_module_struct *ctx = ndpi_init_detection_module(NULL);
    if (!ctx || ndpi_finalize_initialization(ctx) != 0) return 2;
    puts("ready");
    fflush(stdout);
    char line[8200];
    while (fgets(line, sizeof(line), stdin)) {
        line[strcspn(line, "\r\n")] = 0;
        ndpi_protocol_match_result match = {0};
        if (line[0] == '@') puts(classify_udp(ctx, line+1));
        else puts(profile(ndpi_match_string_subprotocol(ctx, line, (unsigned)strlen(line), &match)));
        fflush(stdout);
    }
    ndpi_exit_detection_module(ctx);
    return 0;
}
