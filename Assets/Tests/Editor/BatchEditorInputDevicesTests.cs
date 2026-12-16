#if ULOOP_HAS_INPUT_SYSTEM
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies when a batch Editor gets a virtual keyboard and mouse, and that existing devices are kept. The
    /// fixture base starts each test with no devices and restores the Editor's own ones afterwards. Each startup
    /// case changes one condition from the Editor that is provisioned, so one rejection cannot hide another.
    /// </summary>
    public sealed class BatchEditorInputDevicesTests : InputTestFixture
    {
        private static readonly string[] UloopBatchArguments = { "Unity", "-batchmode", "-launchedByUloop" };

        /// <summary>
        /// Verifies a batch Editor without devices gets exactly one virtual keyboard and mouse, both current.
        /// </summary>
        [Test]
        public void EnsureKeyboardAndMouseAddsBothWhenNoneExist()
        {
            BatchEditorInputDevices.EnsureKeyboardAndMouse(true);

            Assert.That(InputSystem.devices.Count, Is.EqualTo(2));
            Keyboard keyboard = InputSystem.GetDevice<Keyboard>();
            Mouse mouse = InputSystem.GetDevice<Mouse>();
            Assert.That(keyboard, Is.Not.Null);
            Assert.That(mouse, Is.Not.Null);
            Assert.That(keyboard.native, Is.False);
            Assert.That(mouse.native, Is.False);
            Assert.That(Keyboard.current, Is.SameAs(keyboard));
            Assert.That(Mouse.current, Is.SameAs(mouse));
        }

        /// <summary>
        /// Verifies only the mouse is added when a keyboard already exists.
        /// </summary>
        [Test]
        public void EnsureKeyboardAndMouseAddsOnlyTheMissingOne()
        {
            Keyboard existingKeyboard = InputSystem.AddDevice<Keyboard>();

            BatchEditorInputDevices.EnsureKeyboardAndMouse(true);

            Assert.That(InputSystem.devices.Count, Is.EqualTo(2));
            Assert.That(InputSystem.GetDevice<Keyboard>(), Is.SameAs(existingKeyboard));
            Assert.That(InputSystem.GetDevice<Mouse>(), Is.Not.Null);
        }

        /// <summary>
        /// Verifies nothing is added or replaced when both devices already exist.
        /// </summary>
        [Test]
        public void EnsureKeyboardAndMouseKeepsExistingDevices()
        {
            Keyboard existingKeyboard = InputSystem.AddDevice<Keyboard>();
            Mouse existingMouse = InputSystem.AddDevice<Mouse>();

            BatchEditorInputDevices.EnsureKeyboardAndMouse(true);

            Assert.That(InputSystem.devices.Count, Is.EqualTo(2));
            Assert.That(Keyboard.current, Is.SameAs(existingKeyboard));
            Assert.That(Mouse.current, Is.SameAs(existingMouse));
        }

        /// <summary>
        /// Verifies a GUI Editor gets no virtual device, even when its Input System has none.
        /// </summary>
        [Test]
        public void EnsureKeyboardAndMouseDoesNothingOutsideBatchMode()
        {
            BatchEditorInputDevices.EnsureKeyboardAndMouse(false);

            Assert.That(InputSystem.devices.Count, Is.EqualTo(0));
        }

        /// <summary>
        /// Verifies a Windows batch Editor that uloop launched gets its devices at startup.
        /// </summary>
        [Test]
        public void ShouldProvisionAtStartupForUloopWindowsBatchEditor()
        {
            Assert.That(
                BatchEditorInputDevices.ShouldProvisionAtStartup(
                    true, RuntimePlatform.WindowsEditor, UloopBatchArguments, false),
                Is.True);
        }

        /// <summary>
        /// Verifies macOS and Linux batch Editors, which have native devices, are left alone at startup.
        /// </summary>
        [TestCase(RuntimePlatform.OSXEditor)]
        [TestCase(RuntimePlatform.LinuxEditor)]
        public void ShouldProvisionAtStartupSkipsMacAndLinux(RuntimePlatform platform)
        {
            Assert.That(
                BatchEditorInputDevices.ShouldProvisionAtStartup(true, platform, UloopBatchArguments, false),
                Is.False);
        }

        /// <summary>
        /// Verifies a Windows GUI Editor is left alone at startup.
        /// </summary>
        [Test]
        public void ShouldProvisionAtStartupNeedsBatchMode()
        {
            Assert.That(
                BatchEditorInputDevices.ShouldProvisionAtStartup(
                    false, RuntimePlatform.WindowsEditor, UloopBatchArguments, false),
                Is.False);
        }

        /// <summary>
        /// Verifies a batch Editor without uloop's exact launch flag is left alone at startup.
        /// </summary>
        [TestCase("-nographics")]
        [TestCase("-launchedByUloopX")]
        public void ShouldProvisionAtStartupNeedsLaunchFlag(string otherArgument)
        {
            string[] commandLineArgs = { "Unity", "-batchmode", otherArgument };

            Assert.That(
                BatchEditorInputDevices.ShouldProvisionAtStartup(
                    true, RuntimePlatform.WindowsEditor, commandLineArgs, false),
                Is.False);
        }

        /// <summary>
        /// Verifies an asset import worker, which inherits the launch arguments, gets no devices at startup.
        /// </summary>
        [Test]
        public void ShouldProvisionAtStartupSkipsImportWorker()
        {
            Assert.That(
                BatchEditorInputDevices.ShouldProvisionAtStartup(
                    true, RuntimePlatform.WindowsEditor, UloopBatchArguments, true),
                Is.False);
        }
    }
}
#endif
