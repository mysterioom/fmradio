// SPDX-License-Identifier: GPL-2.0-or-later
// Standalone welle.io frontend. stdin takes decimal service IDs, one per line.
// stdout packets: type, service ID or PCM rate, byte count (three uint32 LE), payload.
#include "radio-receiver.h"
#include "rtl_tcp.h"
#include "channels.h"
#include <iostream>
#include <map>
#include <poll.h>
#include <unistd.h>

namespace {
std::mutex output;
FILE* stream;

void sendPacket(uint32_t type, uint32_t value, const void* data, uint32_t size)
{
    const uint32_t header[] = {type, value, size};
    std::lock_guard<std::mutex> guard(output);
    if (fwrite(header, sizeof header, 1, stream) != 1 ||
        fwrite(data, 1, size, stream) != size || fflush(stream) != 0)
        std::_Exit(1);
}

struct Controller final : RadioControllerInterface, ProgrammeHandlerInterface {
    void onNewAudio(std::vector<int16_t>&& pcm, int rate, const std::string&) override
    {
        if (!pcm.empty()) sendPacket(2, rate, pcm.data(), pcm.size() * sizeof(int16_t));
    }

    void onNewDynamicLabel(const std::string& label) override
    {
        sendPacket(3, 0, label.data(), label.size());
    }

    void onInputFailure() override { std::_Exit(2); }
    void onSNR(float) override {}
    void onFrequencyCorrectorChange(int, int) override {}
    void onSyncChange(char) override {}
    void onSignalPresence(bool) override {}
    void onServiceDetected(uint32_t) override {}
    void onNewEnsemble(uint16_t) override {}
    void onSetEnsembleLabel(DabLabel&) override {}
    void onDateTimeUpdate(const dab_date_time_t&) override {}
    void onFIBDecodeSuccess(bool, const uint8_t*) override {}
    void onNewImpulseResponse(std::vector<float>&&) override {}
    void onConstellationPoints(std::vector<DSPCOMPLEX>&&) override {}
    void onNewNullSymbol(std::vector<DSPCOMPLEX>&&) override {}
    void onTIIMeasurement(tii_measurement_t&&) override {}
    void onMessage(message_level_t, const std::string&, const std::string&) override {}
    void onFrameErrors(int) override {}
    void onRsErrors(bool, int) override {}
    void onAacErrors(int) override {}
    void onMOT(const mot_file_t&) override {}
    void onPADLengthError(size_t, size_t) override {}
};
}

int main(int argc, char** argv)
{
    if (argc != 3) return 1;
    // Keep diagnostic output from third-party codecs off the PCM pipe.
    stream = fdopen(dup(STDOUT_FILENO), "wb");
    if (!stream || dup2(STDERR_FILENO, STDOUT_FILENO) < 0) return 1;
    Channels channels;
    int frequency = channels.getFrequency(argv[1]);
    if (!frequency) return 1;

    Controller events;
    CRTL_TCP_Client input(events);
    input.setServerAddress("127.0.0.1");
    input.setPort(std::stoi(argv[2]));
    input.setFrequency(frequency);
    input.setAgc(true);
    RadioReceiver receiver(events, input, RadioReceiverOptions{});
    receiver.restart(false);

    std::map<uint32_t, std::string> announced;
    pollfd control{STDIN_FILENO, POLLIN, 0};
    uint32_t selected = 0;
    for (;;) {
        int ready = poll(&control, 1, 350);
        if (ready < 0) break;
        if (ready > 0) {
            uint32_t id;
            if (!(std::cin >> id) || !id) break;
            selected = id;
        }
        for (const auto& service : receiver.getServiceList()) {
            if (!receiver.serviceHasAudioComponent(service)) continue;
            const auto id = service.serviceId;
            const auto label = service.serviceLabel.utf8_label();
            if (!label.empty() && announced[id] != label) {
                announced[id] = label;
                sendPacket(1, id, label.data(), label.size());
            }
            if (selected == id && receiver.playSingleProgramme(events, "", service))
                selected = 0;
        }
    }
    receiver.stop();
}
