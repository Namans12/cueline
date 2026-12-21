Cueline for Windows: third-party licences
=========================================

Follow my voice recognises speech on this PC only, with Vosk and a small English
model. Nothing you say is sent anywhere. These parts come with Cueline, and each
one's licence text is in this folder.

Part                                  Files beside Cueline.exe                Licence file
------------------------------------  --------------------------------------  ---------------------------------------
Vosk 0.3.38 (Alpha Cephei Inc.)       Vosk (inside Cueline.exe), libvosk.dll  Apache-2.0.txt (notice below)
Kaldi speech recognition toolkit      libvosk.dll                             Apache-2.0.txt (notice below)
OpenFst                               libvosk.dll                             Apache-2.0.txt (notice below)
English speech model                  models\vosk-model-small-en-us-0.15\     Apache-2.0.txt (notice below)
OpenBLAS                              libvosk.dll                             OpenBLAS-BSD-3-Clause.txt
CLAPACK                               libvosk.dll                             CLAPACK-BSD.txt
GCC runtime (libstdc++, libgcc)       libstdc++-6.dll, libgcc_s_seh-1.dll     GPL-3.0.txt with
                                                                              GCC-Runtime-Library-Exception-3.1.txt
mingw-w64 winpthreads                 libwinpthread-1.dll                     mingw-w64-winpthreads.txt

The GCC runtime libraries are covered by the GNU General Public License,
version 3 or later, with the GCC Runtime Library Exception, version 3.1. The
exception allows them to be shipped with any program, so Cueline itself is not
covered by the GPL.


Notices for the Apache 2.0 parts
--------------------------------

Vosk speech recognition toolkit
Copyright 2019-2022 Alpha Cephei Inc.
Licensed under the Apache License, Version 2.0 (see Apache-2.0.txt).

vosk-model-small-en-us-0.15 (US English model for mobile Vosk applications)
Copyright 2020 Alpha Cephei Inc.
Licensed under the Apache License, Version 2.0 (see Apache-2.0.txt).
The model files are shipped unchanged.

Kaldi
Copyright 2009-2020 Johns Hopkins University, Microsoft Corporation, Saarland
University, Brno University of Technology and the other Kaldi authors.
Licensed under the Apache License, Version 2.0 (see Apache-2.0.txt).

OpenFst
Copyright 2005-2020 Google LLC and the other OpenFst authors.
Licensed under the Apache License, Version 2.0 (see Apache-2.0.txt).

Each of these is distributed on an "AS IS" BASIS, WITHOUT WARRANTIES OR
CONDITIONS OF ANY KIND, either express or implied. See the License for the
specific language governing permissions and limitations under the License.
