"""Makes the sounds of Computer chat, from nothing but sine waves.

They are part of WorkOps and use no recording or sample of anybody else. Needs only Python:

    python3 scripts/make-chat-sounds.py
"""
import array
import math
import pathlib
import wave

RATE = 44100
FOLDER = pathlib.Path(__file__).parent.parent / "apps/desktop/WinWork.Core/FileSharing/Sounds"


def tone(start, length, pitch, loud, fade, to=None, overtones=((1, 1.0),)):
    """A note that starts softly within 4 ms and dies away. With "to" it glides there."""
    return dict(start=start, length=length, pitch=pitch, to=to or pitch, loud=loud, fade=fade, overtones=overtones)


# A wooden bar sounds at its pitch and, much shorter, about four times higher.
WOOD = ((1, 1.0), (3.93, 0.22), (2, 0.10))
SOUNDS = {
    # Somebody wrote: two notes going up a fourth.
    "message": [tone(0.00, 0.55, 659.26, 0.30, 9, overtones=WOOD), tone(0.11, 0.60, 880.00, 0.33, 8, overtones=WOOD)],
    # The same, into the conversation that is open: one soft low note.
    "in-chat": [tone(0.00, 0.22, 587.33, 0.30, 22, overtones=WOOD)],
    # What was written here left: a short glide up.
    "sent": [tone(0.00, 0.16, 480.00, 0.26, 20, to=960.00)],
}


def render(notes):
    samples = [0.0] * int(RATE * (max(n["start"] + n["length"] for n in notes) + 0.02))
    for note in notes:
        phase = 0.0
        count = int(RATE * note["length"])
        for i in range(count):
            t = i / RATE
            phase += 2 * math.pi * (note["pitch"] + (note["to"] - note["pitch"]) * i / count) / RATE
            shape = min(1, t / 0.004) * min(1, (count - i) / (RATE * 0.02))
            value = sum(part * math.sin(phase * times) * math.exp(-note["fade"] * t * times ** 0.7) for times, part in note["overtones"])
            samples[int(RATE * note["start"]) + i] += note["loud"] * shape * value
    return array.array("h", (round(32767 * max(-1, min(1, s))) for s in samples))


FOLDER.mkdir(exist_ok=True)
for name, notes in SOUNDS.items():
    with wave.open(str(FOLDER / f"{name}.wav"), "wb") as file:
        file.setparams((1, 2, RATE, 0, "NONE", ""))
        file.writeframes(render(notes).tobytes())
    print(name)
