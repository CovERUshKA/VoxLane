"""Pass --tone to inject half a second of quiet test audio into the microphone."""

import argparse
import math
import time
from sharedmic import Client


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--tone", action="store_true", help="send a quiet 440 Hz tone")
    parser.add_argument("--pipe", help="local pipe name for a synthetic test server")
    args = parser.parse_args()
    if not args.tone:
        parser.print_help()
        return
    with Client(args.pipe) as client:
        start = time.monotonic()
        for frame in range(50):
            samples = [min(1, n / 480, (23999 - n) / 480) * math.sin(math.tau * 440 * n / 48000)
                       for n in range(frame * 480, (frame + 1) * 480)]
            client.push(samples, gain=.20)
            time.sleep(max(0, start + (frame + 1) * .01 - time.monotonic()))
        print(client.poll())
        time.sleep(.18)


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError) as error:
        raise SystemExit(f"SharedMic: {error}")
