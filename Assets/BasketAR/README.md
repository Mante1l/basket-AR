# Basket AR

Open **Assets/BasketAR/BasketAR.unity** in Unity 6000.3.10f1. The original 2D
sample is unchanged and remains the second enabled scene in the build. Open the
AR scene and press Play for the mouse preview: click to place the stand, then
drag upward and release. A tap without an upward swipe does not throw.

## Phone
1. In Unity Hub, install the Android build module (with SDK/NDK and OpenJDK)
   or use a Mac with the iOS build module and Xcode. Let Package Manager resolve
   the matching AR Foundation, ARCore and ARKit 6.3.1 packages.
2. Choose **Basket AR / Configure mobile AR**, then **Validate scene and scoring**.
   Build for a supported ARCore or ARKit device. Android uses IL2CPP, ARM64,
   OpenGLES3; iOS asks for camera permission. Keep the AR scene first when
   creating a custom Unity Build Profile.
3. Grant camera access, scan a textured, well-lit real floor and tap it. Known
   non-floor surfaces are excluded. Where the device cannot classify surfaces,
   the app uses an upward horizontal plane sufficiently below the camera; point
   at the floor rather than furniture. No phone-swing or real throw is needed.
4. Raise the phone toward the ring, swipe upward and release. Changing swipe
   direction and strength changes the shot. A completed downward passage scores
   once and sends three bursts behind the hoop. A missed throw or a make returns
   the ball for the next shot.

## Verification
- Unity editor command-line method: `-batchmode -nographics -projectPath <basket> -executeMethod BasketAREditor.ValidateBatch -quit -logFile <project-local-log>`.
- `BASKET_AR_VALIDATION_OK` confirms the checks listed by the validator. Each
  platform has a separate `BASKET_AR_TARGET` line. The validator never claims
  to test camera permissions, live floor detection or tracking on physical hardware.
- On device: verify first-launch permission, scan and place, walk sideways to
  check anchoring, attempt a center make, a distinct miss, and several consecutive
  swipes. Cover/uncover the camera to check tracking-loss feedback.
