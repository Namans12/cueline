#!/bin/sh
# Put a Cueline voice WAV onto a video. The WAV already starts at video time 0:00, so no offset is needed.
# Cleans and levels the voice: high-pass at 80 Hz, light denoise, gentle compression, loudness to -16 LUFS.
#
# usage: tools/merge.sh video.mp4 voice.wav [out.mp4] [nudge-seconds]
#   nudge-seconds: optional extra shift, + makes the voice later, - earlier (e.g. 0.05)
set -e
[ $# -ge 2 ] || { echo "usage: $0 video.mp4 voice.wav [out.mp4] [nudge-seconds]"; exit 2; }
command -v ffmpeg >/dev/null || { echo "ffmpeg is not installed (macOS: brew install ffmpeg)"; exit 2; }
video="$1"; voice="$2"; out="${3:-${video%.*}-voiced.mp4}"; nudge="${4:-0}"

shift_filter=""
case "$nudge" in
  -*) shift_filter="atrim=start=${nudge#-},asetpts=PTS-STARTPTS," ;;
  0|0.0|"") ;;
  *) ms=$(awk "BEGIN{printf \"%d\", $nudge*1000}"); shift_filter="adelay=${ms}:all=1," ;;
esac

ffmpeg -loglevel error -y -i "$video" -i "$voice" \
  -filter_complex "[1:a]${shift_filter}highpass=f=80,afftdn=nr=10:nf=-45,acompressor=threshold=-20dB:ratio=3:attack=5:release=120,loudnorm=I=-16:TP=-1.5:LRA=9,apad[a]" \
  -map 0:v -map "[a]" -c:v copy -c:a aac -b:a 192k -shortest -movflags +faststart "$out"
echo "wrote $out"
