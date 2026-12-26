using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.InternalAPIBridge;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies the game-view-mode use case against a fake Editor port, without a DockArea.
    /// </summary>
    public sealed class GameViewModeUseCaseTests
    {
        private static readonly Vector2 LandscapeSize = new(1920f, 1080f);
        private static readonly Vector2 PortraitSize = new(1080f, 1920f);

        private static OrientationPolicy EverythingAllowed()
        {
            return new OrientationPolicy(UIOrientation.AutoRotation, true, true, true, true);
        }

        private static GameViewModeSchema Request(GameViewModeTarget? to)
        {
            return new GameViewModeSchema { To = to };
        }

        private static GameViewModeSchema DeviceRequest(GameViewModeTarget? to, string device)
        {
            return new GameViewModeSchema { To = to, Device = device };
        }

        private static GameViewModeSchema ListRequest()
        {
            return new GameViewModeSchema { ListDevices = true };
        }

        private static int IndexOfRotationCall(FakeGameViewSwitchPort port)
        {
            return port.Calls.FindIndex(call => call.StartsWith("TrySetSimulatorRotation", StringComparison.Ordinal));
        }

        [Test]
        public void Execute_WithoutTargetOnGameView_ReportsWithoutChanging()
        {
            // Verifies omitting --to only reports the current Game view and touches nothing.
            FakeGameViewSwitchPort port = new() { Kind = PlayModeViewKind.GameView };

            GameViewModeResponse response = new GameViewModeUseCase(port).Execute(Request(null));

            Assert.That(port.CountCalls("SwapMainViewTo"), Is.Zero);
            Assert.That(port.CountCalls("OpenView"), Is.Zero);
            Assert.That(port.CountCalls("TrySetSimulatorRotation"), Is.Zero);
            Assert.That(response.Success, Is.True);
            Assert.That(response.Changed, Is.False);
            Assert.That(response.PreviousView, Is.EqualTo("GameView"));
            Assert.That(response.View, Is.EqualTo("GameView"));
            Assert.That(JObject.FromObject(response)["SimulatorOrientation"], Is.Null);
        }

        [Test]
        public void Execute_WithoutTargetOnSimulator_ReportsRenderedOrientation()
        {
            // Verifies the status form includes the Simulator's rendered orientation.
            FakeGameViewSwitchPort port = new() { Kind = PlayModeViewKind.Simulator, Rendered = "Portrait" };

            GameViewModeResponse response = new GameViewModeUseCase(port).Execute(Request(null));

            Assert.That(response.Changed, Is.False);
            Assert.That(response.View, Is.EqualTo("Simulator"));
            Assert.That(response.SimulatorOrientation, Is.EqualTo("Portrait"));
        }

        [Test]
        public void Execute_WithoutTargetAndNoView_ReportsNone()
        {
            // Verifies the status form reports "None" when no Play Mode view is open.
            FakeGameViewSwitchPort port = new() { Kind = PlayModeViewKind.None };

            GameViewModeResponse response = new GameViewModeUseCase(port).Execute(Request(null));

            Assert.That(response.View, Is.EqualTo("None"));
            Assert.That(response.Changed, Is.False);
        }

        [Test]
        public void Execute_SimulatorFromLandscapeGameView_SwapsAfterReadingSizeAndRotatesToLandscapeLeft()
        {
            // Verifies the Game view size is read before the swap and the device is rotated to 270.
            FakeGameViewSwitchPort port = new()
            {
                Kind = PlayModeViewKind.GameView,
                TargetSize = LandscapeSize,
                Policy = EverythingAllowed(),
                Rendered = "Portrait",
            };

            GameViewModeResponse response =
                new GameViewModeUseCase(port).Execute(Request(GameViewModeTarget.Simulator));

            Assert.That(port.IndexOfCall("GetMainViewTargetSize"), Is.LessThan(port.IndexOfCall("SwapMainViewTo:Simulator")));
            Assert.That(port.CountCalls("SwapMainViewTo"), Is.EqualTo(1));
            Assert.That(port.Calls, Does.Contain("TrySetSimulatorRotation:270"));
            Assert.That(port.CountCalls("TrySetSimulatorRotation"), Is.EqualTo(1));
            Assert.That(response.Changed, Is.True);
            Assert.That(response.PreviousView, Is.EqualTo("GameView"));
            Assert.That(response.View, Is.EqualTo("Simulator"));
            Assert.That(response.SimulatorOrientation, Is.EqualTo("LandscapeLeft"));
            Assert.That(response.Message, Does.Contain("rotated the device to landscape"));
            Assert.That(response.Warning, Is.Empty);
        }

        [Test]
        public void Execute_SimulatorFromPortraitGameView_RotatesToPortrait()
        {
            // Verifies a tall Game view rotates the device upright (0 degrees).
            FakeGameViewSwitchPort port = new()
            {
                Kind = PlayModeViewKind.GameView,
                TargetSize = PortraitSize,
                Policy = EverythingAllowed(),
                Rendered = "LandscapeLeft",
            };

            GameViewModeResponse response =
                new GameViewModeUseCase(port).Execute(Request(GameViewModeTarget.Simulator));

            Assert.That(port.Calls, Does.Contain("TrySetSimulatorRotation:0"));
            Assert.That(response.SimulatorOrientation, Is.EqualTo("Portrait"));
        }

        [Test]
        public void Execute_SimulatorWhenLandscapeIsNotRenderable_SwapsWithoutRotatingAndWarns()
        {
            // Verifies a portrait-only project gets the Simulator but no rotation, plus a warning.
            FakeGameViewSwitchPort port = new()
            {
                Kind = PlayModeViewKind.Other,
                TargetSize = LandscapeSize,
                Policy = new OrientationPolicy(UIOrientation.Portrait, true, true, true, true),
                Rendered = "Portrait",
            };

            GameViewModeResponse response =
                new GameViewModeUseCase(port).Execute(Request(GameViewModeTarget.Simulator));

            Assert.That(port.CountCalls("SwapMainViewTo"), Is.EqualTo(1));
            Assert.That(port.CountCalls("TrySetSimulatorRotation"), Is.Zero);
            Assert.That(response.Warning, Does.Contain("landscape"));
            Assert.That(response.SimulatorOrientation, Is.EqualTo("Portrait"));
            Assert.That(response.Message, Does.Not.Contain("rotated"));
            Assert.That(response.Changed, Is.True);
        }

        [Test]
        public void Execute_SimulatorWhenRotationCannotBeApplied_WarnsWithoutClaimingRotation()
        {
            // Verifies a failed rotation is reported as such, without the device-support warning.
            FakeGameViewSwitchPort port = new()
            {
                Kind = PlayModeViewKind.GameView,
                TargetSize = LandscapeSize,
                Policy = EverythingAllowed(),
                RotationApplies = false,
                Rendered = "Portrait",
            };

            GameViewModeResponse response =
                new GameViewModeUseCase(port).Execute(Request(GameViewModeTarget.Simulator));

            Assert.That(port.Calls, Does.Contain("TrySetSimulatorRotation:270"));
            Assert.That(response.Warning, Does.Contain("could not be applied"));
            Assert.That(response.Warning, Does.Not.Contain("may not support"));
            Assert.That(response.Message, Does.Not.Contain("rotated"));
            Assert.That(response.SimulatorOrientation, Is.EqualTo("Portrait"));
            Assert.That(response.Changed, Is.True);
            Assert.That(response.View, Is.EqualTo("Simulator"));
        }

        [Test]
        public void Execute_SimulatorWhenDeviceIgnoresRotation_WarnsAboutDeviceSupport()
        {
            // Verifies a rotation the selected device does not render produces the support warning.
            FakeGameViewSwitchPort port = new()
            {
                Kind = PlayModeViewKind.GameView,
                TargetSize = LandscapeSize,
                Policy = EverythingAllowed(),
                RotationApplies = true,
                RenderedOverride = "Portrait",
            };

            GameViewModeResponse response =
                new GameViewModeUseCase(port).Execute(Request(GameViewModeTarget.Simulator));

            Assert.That(response.Warning, Does.Contain("may not support"));
            Assert.That(response.SimulatorOrientation, Is.EqualTo("Portrait"));
        }

        [Test]
        public void Execute_SimulatorWhenAlreadySimulator_ChangesNothing()
        {
            // Verifies asking for the Simulator while it is showing swaps and rotates nothing.
            FakeGameViewSwitchPort port = new() { Kind = PlayModeViewKind.Simulator, Rendered = "LandscapeLeft" };

            GameViewModeResponse response =
                new GameViewModeUseCase(port).Execute(Request(GameViewModeTarget.Simulator));

            Assert.That(port.CountCalls("SwapMainViewTo"), Is.Zero);
            Assert.That(port.CountCalls("TrySetSimulatorRotation"), Is.Zero);
            Assert.That(response.Changed, Is.False);
            Assert.That(response.Message, Does.Contain("already"));
            Assert.That(response.SimulatorOrientation, Is.EqualTo("LandscapeLeft"));
        }

        [Test]
        public void Execute_SimulatorWhenNoViewIsOpen_OpensSimulatorWithoutRotating()
        {
            // Verifies a missing Play Mode view is replaced by a new Simulator window, rotation untouched.
            FakeGameViewSwitchPort port = new() { Kind = PlayModeViewKind.None };

            GameViewModeResponse response =
                new GameViewModeUseCase(port).Execute(Request(GameViewModeTarget.Simulator));

            Assert.That(port.CountCalls("OpenView:Simulator"), Is.EqualTo(1));
            Assert.That(port.CountCalls("SwapMainViewTo"), Is.Zero);
            Assert.That(port.CountCalls("TrySetSimulatorRotation"), Is.Zero);
            Assert.That(response.Changed, Is.True);
            Assert.That(response.PreviousView, Is.EqualTo("None"));
            Assert.That(response.View, Is.EqualTo("Simulator"));
        }

        [Test]
        public void Execute_GameViewWithoutGraphicsDevice_RefusesWithoutOpening()
        {
            // Verifies a batch Editor without a graphics device opens no Game view, because Unity logs an error for
            // every window it tries to create there.
            FakeGameViewSwitchPort port = new() { Kind = PlayModeViewKind.None, ViewsShowable = false };

            GameViewModeResponse response =
                new GameViewModeUseCase(port).Execute(Request(GameViewModeTarget.GameView));

            Assert.That(response.Success, Is.False);
            Assert.That(response.Message, Does.Contain("no graphics device"));
            Assert.That(response.Message, Does.Contain("set-game-view-size"));
            Assert.That(response.View, Is.EqualTo("None"));
            Assert.That(response.Changed, Is.False);
            Assert.That(port.CountCalls("OpenView"), Is.Zero);
            Assert.That(port.CountCalls("SwapMainViewTo"), Is.Zero);
        }

        [Test]
        public void Execute_DeviceWithoutGraphicsDevice_RefusesBeforeLoadingDevices()
        {
            // Verifies a --device request, which means the Simulator, is refused the same way before any device list
            // is loaded or any view is opened.
            FakeGameViewSwitchPort port = new() { Kind = PlayModeViewKind.None, ViewsShowable = false };

            GameViewModeResponse response =
                new GameViewModeUseCase(port).Execute(DeviceRequest(null, "iPhone 12"));

            Assert.That(response.Success, Is.False);
            Assert.That(response.Message, Does.Contain("no graphics device"));
            Assert.That(port.CountCalls("LoadSimulatorDeviceNames"), Is.Zero);
            Assert.That(port.CountCalls("OpenView"), Is.Zero);
        }

        [Test]
        public void Execute_WithoutTargetWithoutGraphicsDevice_StillReports()
        {
            // Verifies reading the current view still works in a batch Editor without a graphics device.
            FakeGameViewSwitchPort port = new() { Kind = PlayModeViewKind.None, ViewsShowable = false };

            GameViewModeResponse response = new GameViewModeUseCase(port).Execute(Request(null));

            Assert.That(response.Success, Is.True);
            Assert.That(response.View, Is.EqualTo("None"));
        }

        [Test]
        public void Execute_ListDevicesWithoutGraphicsDevice_StillLists()
        {
            // Verifies listing the Simulator's devices still works without a graphics device, because it opens no view.
            FakeGameViewSwitchPort port = new() { Kind = PlayModeViewKind.None, ViewsShowable = false };

            GameViewModeResponse response = new GameViewModeUseCase(port).Execute(ListRequest());

            Assert.That(response.Success, Is.True);
            Assert.That(response.AvailableDevices, Is.EqualTo(port.DeviceNames.ToArray()));
            Assert.That(port.CountCalls("OpenView"), Is.Zero);
        }

        [Test]
        public void Execute_SimulatorWhenSimulatorIsUnavailable_FailsBeforeTouchingTheView()
        {
            // Verifies an Editor without the Device Simulator gets a failed response and no swap.
            FakeGameViewSwitchPort port = new() { Kind = PlayModeViewKind.GameView, SimulatorAvailable = false };

            GameViewModeResponse response =
                new GameViewModeUseCase(port).Execute(Request(GameViewModeTarget.Simulator));

            Assert.That(response.Success, Is.False);
            Assert.That(port.CountCalls("SwapMainViewTo"), Is.Zero);
            Assert.That(port.CountCalls("OpenView"), Is.Zero);
            Assert.That(response.View, Is.EqualTo("GameView"));
            Assert.That(response.Message, Does.Contain("Device Simulator"));
        }

        [Test]
        public void Execute_SimulatorWhenNoViewIsOpenAndSimulatorIsUnavailable_FailsWithoutOpening()
        {
            // Verifies the availability check runs before the open path, so nothing is opened when
            // there is no view and no Simulator to open.
            FakeGameViewSwitchPort port = new() { Kind = PlayModeViewKind.None, SimulatorAvailable = false };

            GameViewModeResponse response =
                new GameViewModeUseCase(port).Execute(Request(GameViewModeTarget.Simulator));

            Assert.That(response.Success, Is.False);
            Assert.That(port.CountCalls("OpenView"), Is.Zero);
            Assert.That(port.CountCalls("SwapMainViewTo"), Is.Zero);
            Assert.That(response.View, Is.EqualTo("None"));
            Assert.That(response.Changed, Is.False);
        }

        [Test]
        public void Execute_GameViewFromSimulator_SwapsBackWithoutOrientation()
        {
            // Verifies switching back needs no size read and reports no Simulator orientation.
            FakeGameViewSwitchPort port = new() { Kind = PlayModeViewKind.Simulator };

            GameViewModeResponse response =
                new GameViewModeUseCase(port).Execute(Request(GameViewModeTarget.GameView));

            Assert.That(port.CountCalls("SwapMainViewTo:GameView"), Is.EqualTo(1));
            Assert.That(port.CountCalls("GetMainViewTargetSize"), Is.Zero);
            Assert.That(response.Changed, Is.True);
            Assert.That(response.View, Is.EqualTo("GameView"));
            Assert.That(JObject.FromObject(response)["SimulatorOrientation"], Is.Null);
        }

        [Test]
        public void Execute_GameViewWhenAlreadyGameView_ChangesNothing()
        {
            // Verifies asking for the Game view while it is showing is a no-op.
            FakeGameViewSwitchPort port = new() { Kind = PlayModeViewKind.GameView };

            GameViewModeResponse response =
                new GameViewModeUseCase(port).Execute(Request(GameViewModeTarget.GameView));

            Assert.That(port.CountCalls("SwapMainViewTo"), Is.Zero);
            Assert.That(port.CountCalls("OpenView"), Is.Zero);
            Assert.That(port.CountCalls("TrySetSimulatorRotation"), Is.Zero);
            Assert.That(response.Changed, Is.False);
        }

        [Test]
        public void Execute_GameViewWhenNoViewIsOpen_OpensGameView()
        {
            // Verifies a missing Play Mode view is replaced by a new Game view window.
            FakeGameViewSwitchPort port = new() { Kind = PlayModeViewKind.None };

            GameViewModeResponse response =
                new GameViewModeUseCase(port).Execute(Request(GameViewModeTarget.GameView));

            Assert.That(port.CountCalls("OpenView:GameView"), Is.EqualTo(1));
            Assert.That(response.Changed, Is.True);
            Assert.That(response.View, Is.EqualTo("GameView"));
        }

        [Test]
        public void Execute_WhenSwapThrows_PropagatesWithoutRotating()
        {
            // Verifies a swap failure surfaces as the tool error and no rotation is attempted.
            FakeGameViewSwitchPort port = new()
            {
                Kind = PlayModeViewKind.GameView,
                TargetSize = LandscapeSize,
                SwapException = new InvalidOperationException("did not switch"),
            };

            Assert.That(
                () => new GameViewModeUseCase(port).Execute(Request(GameViewModeTarget.Simulator)),
                Throws.InvalidOperationException);
            Assert.That(port.CountCalls("TrySetSimulatorRotation"), Is.Zero);
        }

        [Test]
        public void Execute_DeviceWithGameViewTarget_IsRejectedBeforeTouchingTheView()
        {
            // Verifies --device together with --to GameView fails without any Editor call.
            FakeGameViewSwitchPort port = new() { Kind = PlayModeViewKind.Simulator };

            GameViewModeResponse response =
                new GameViewModeUseCase(port).Execute(DeviceRequest(GameViewModeTarget.GameView, "iPhone 12"));

            Assert.That(response.Success, Is.False);
            Assert.That(response.Message, Does.Contain("--to Simulator"));
            Assert.That(response.View, Is.EqualTo("Simulator"));
            Assert.That(response.Changed, Is.False);
            Assert.That(port.CountCalls("SwapMainViewTo"), Is.Zero);
            Assert.That(port.CountCalls("LoadSimulatorDeviceNames"), Is.Zero);
            Assert.That(port.CountCalls("SetSimulatorDevice"), Is.Zero);
        }

        [Test]
        public void Execute_BlankDevice_IsRejectedWithoutLoadingDevices()
        {
            // Verifies a whitespace-only device name fails before the device list is read.
            FakeGameViewSwitchPort port = new();

            GameViewModeResponse response = new GameViewModeUseCase(port).Execute(DeviceRequest(null, "   "));

            Assert.That(response.Success, Is.False);
            Assert.That(response.Message, Does.Contain("device name"));
            Assert.That(response.Changed, Is.False);
            Assert.That(port.CountCalls("LoadSimulatorDeviceNames"), Is.Zero);
            Assert.That(port.CountCalls("SwapMainViewTo"), Is.Zero);
        }

        [Test]
        public void Execute_DeviceAlone_ImpliesSimulatorAndSelectsBeforeRotating()
        {
            // Verifies --device without --to swaps to the Simulator, selects the device after the
            // swap and before the rotation, and reports the device.
            FakeGameViewSwitchPort port = new() { TargetSize = LandscapeSize };

            GameViewModeResponse response = new GameViewModeUseCase(port).Execute(DeviceRequest(null, "iPhone 12"));

            Assert.That(response.Success, Is.True);
            Assert.That(response.View, Is.EqualTo("Simulator"));
            Assert.That(response.Changed, Is.True);
            Assert.That(response.Device, Is.EqualTo("Apple iPhone 12"));
            Assert.That(response.SimulatorOrientation, Is.EqualTo("LandscapeLeft"));
            Assert.That(response.Message, Does.Contain("shows Apple iPhone 12"));
            int swap = port.IndexOfCall("SwapMainViewTo:Simulator");
            int select = port.IndexOfCall("SetSimulatorDevice:Apple iPhone 12");
            int rotate = IndexOfRotationCall(port);
            Assert.That(swap, Is.GreaterThanOrEqualTo(0));
            Assert.That(select, Is.GreaterThan(swap));
            Assert.That(rotate, Is.GreaterThan(select));
        }

        [Test]
        public void Execute_DeviceWithSimulatorTarget_SelectsTheDevice()
        {
            // Verifies an explicit --to Simulator with --device takes the same path as --device alone.
            FakeGameViewSwitchPort port = new();

            GameViewModeResponse response =
                new GameViewModeUseCase(port).Execute(DeviceRequest(GameViewModeTarget.Simulator, "iPhone 12"));

            Assert.That(response.Success, Is.True);
            Assert.That(response.Device, Is.EqualTo("Apple iPhone 12"));
            Assert.That(port.CountCalls("SwapMainViewTo:Simulator"), Is.EqualTo(1));
            Assert.That(port.CountCalls("SetSimulatorDevice:Apple iPhone 12"), Is.EqualTo(1));
        }

        [Test]
        public void Execute_DeviceWhenAlreadySimulator_ChangesOnlyTheDevice()
        {
            // Verifies --device on a Simulator already showing another device swaps nothing and
            // selects the device, reporting a change.
            FakeGameViewSwitchPort port = new() { Kind = PlayModeViewKind.Simulator, CurrentDevice = "Google Pixel 5" };

            GameViewModeResponse response = new GameViewModeUseCase(port).Execute(DeviceRequest(null, "iPhone 12"));

            Assert.That(response.Success, Is.True);
            Assert.That(response.PreviousView, Is.EqualTo("Simulator"));
            Assert.That(response.View, Is.EqualTo("Simulator"));
            Assert.That(response.Changed, Is.True);
            Assert.That(response.Device, Is.EqualTo("Apple iPhone 12"));
            Assert.That(response.Message, Does.Contain("Selected Apple iPhone 12"));
            Assert.That(port.CountCalls("SwapMainViewTo"), Is.Zero);
            Assert.That(port.CountCalls("SetSimulatorDevice"), Is.EqualTo(1));
            Assert.That(port.CountCalls("TrySetSimulatorRotation"), Is.Zero);
        }

        [Test]
        public void Execute_DeviceAlreadyShown_IsANoOp()
        {
            // Verifies naming the device the Simulator already shows changes nothing and says so.
            FakeGameViewSwitchPort port = new() { Kind = PlayModeViewKind.Simulator, CurrentDevice = "Apple iPhone 12" };

            GameViewModeResponse response = new GameViewModeUseCase(port).Execute(DeviceRequest(null, "iPhone 12"));

            Assert.That(response.Success, Is.True);
            Assert.That(response.Changed, Is.False);
            Assert.That(response.Device, Is.EqualTo("Apple iPhone 12"));
            Assert.That(response.Message, Does.Contain("already shows Apple iPhone 12"));
            Assert.That(port.CountCalls("SetSimulatorDevice"), Is.Zero);
            Assert.That(port.CountCalls("SwapMainViewTo"), Is.Zero);
        }

        [Test]
        public void Execute_AmbiguousDevice_FailsBeforeSwappingAndListsCandidates()
        {
            // Verifies a name matching several devices fails before the swap and lists only those devices.
            FakeGameViewSwitchPort port = new();

            GameViewModeResponse response = new GameViewModeUseCase(port).Execute(DeviceRequest(null, "iPhone"));

            Assert.That(response.Success, Is.False);
            Assert.That(response.Message, Does.Contain("matches 2 devices"));
            Assert.That(response.AvailableDevices, Is.EqualTo(new[] { "Apple iPhone 12", "Apple iPhone 12 Pro" }));
            Assert.That(response.View, Is.EqualTo("GameView"));
            Assert.That(response.Changed, Is.False);
            Assert.That(port.CountCalls("SwapMainViewTo"), Is.Zero);
            Assert.That(port.CountCalls("SetSimulatorDevice"), Is.Zero);
        }

        [Test]
        public void Execute_UnknownDevice_FailsBeforeSwappingAndListsAllDevices()
        {
            // Verifies a name matching no device fails before the swap and lists every device.
            FakeGameViewSwitchPort port = new();

            GameViewModeResponse response = new GameViewModeUseCase(port).Execute(DeviceRequest(null, "Nokia"));

            Assert.That(response.Success, Is.False);
            Assert.That(response.Message, Does.Contain("No device matches"));
            Assert.That(response.AvailableDevices, Is.EqualTo(port.DeviceNames.ToArray()));
            Assert.That(response.Changed, Is.False);
            Assert.That(port.CountCalls("SwapMainViewTo"), Is.Zero);
        }

        [Test]
        public void Execute_DeviceWhenNoViewIsOpen_OpensThenSelects()
        {
            // Verifies --device with no Play Mode view opens the Simulator and then selects the device.
            FakeGameViewSwitchPort port = new() { Kind = PlayModeViewKind.None };

            GameViewModeResponse response = new GameViewModeUseCase(port).Execute(DeviceRequest(null, "iPhone 12"));

            Assert.That(response.Success, Is.True);
            Assert.That(response.PreviousView, Is.EqualTo("None"));
            Assert.That(response.View, Is.EqualTo("Simulator"));
            Assert.That(response.Changed, Is.True);
            Assert.That(response.Device, Is.EqualTo("Apple iPhone 12"));
            Assert.That(port.IndexOfCall("SetSimulatorDevice:Apple iPhone 12"), Is.GreaterThan(port.IndexOfCall("OpenView:Simulator")));
            Assert.That(port.CountCalls("TrySetSimulatorRotation"), Is.Zero);
        }

        [Test]
        public void Execute_DeviceWhenSimulatorIsUnavailable_FailsWithoutLoadingDevices()
        {
            // Verifies --device on an Editor without the Simulator fails before reading the device list.
            FakeGameViewSwitchPort port = new() { SimulatorAvailable = false };

            GameViewModeResponse response = new GameViewModeUseCase(port).Execute(DeviceRequest(null, "iPhone 12"));

            Assert.That(response.Success, Is.False);
            Assert.That(response.Message, Does.Contain("not available"));
            Assert.That(port.CountCalls("LoadSimulatorDeviceNames"), Is.Zero);
            Assert.That(port.CountCalls("SwapMainViewTo"), Is.Zero);
        }

        [Test]
        public void Execute_SimulatorWithoutDevice_LeavesTheDeviceAlone()
        {
            // Verifies --to Simulator without --device neither reads the device list nor selects a device.
            FakeGameViewSwitchPort port = new();

            GameViewModeResponse response = new GameViewModeUseCase(port).Execute(Request(GameViewModeTarget.Simulator));

            Assert.That(response.Success, Is.True);
            Assert.That(response.Device, Is.EqualTo("Google Pixel 5"));
            Assert.That(port.CountCalls("LoadSimulatorDeviceNames"), Is.Zero);
            Assert.That(port.CountCalls("SetSimulatorDevice"), Is.Zero);
        }

        [Test]
        public void Execute_ReportOnSimulator_IncludesTheDevice()
        {
            // Verifies the no-argument report names the device the Simulator shows.
            FakeGameViewSwitchPort port = new() { Kind = PlayModeViewKind.Simulator, CurrentDevice = "Google Pixel 5" };

            GameViewModeResponse response = new GameViewModeUseCase(port).Execute(Request(null));

            Assert.That(response.Device, Is.EqualTo("Google Pixel 5"));
            Assert.That(response.Changed, Is.False);
            Assert.That(port.CountCalls("SetSimulatorDevice"), Is.Zero);
        }

        [Test]
        public void Execute_ReportOnGameView_OmitsDeviceAndAvailableDevices()
        {
            // Verifies neither device field is serialized when the Game view is showing and no list was asked for.
            FakeGameViewSwitchPort port = new();

            GameViewModeResponse response = new GameViewModeUseCase(port).Execute(Request(null));

            JObject json = JObject.FromObject(response);
            Assert.That(json["Device"], Is.Null);
            Assert.That(json["AvailableDevices"], Is.Null);
        }

        [Test]
        public void Execute_ListDevices_AddsEveryDeviceWithoutChangingTheView()
        {
            // Verifies --list-devices reports every device name and touches nothing.
            FakeGameViewSwitchPort port = new();

            GameViewModeResponse response = new GameViewModeUseCase(port).Execute(ListRequest());

            Assert.That(response.Success, Is.True);
            Assert.That(response.AvailableDevices, Is.EqualTo(port.DeviceNames.ToArray()));
            Assert.That(response.View, Is.EqualTo("GameView"));
            Assert.That(response.Changed, Is.False);
            Assert.That(port.CountCalls("SwapMainViewTo"), Is.Zero);
            Assert.That(port.CountCalls("SetSimulatorDevice"), Is.Zero);
        }

        [Test]
        public void Execute_ListDevicesWhenSimulatorIsUnavailable_Fails()
        {
            // Verifies --list-devices on an Editor without the Simulator fails instead of listing nothing.
            FakeGameViewSwitchPort port = new() { SimulatorAvailable = false };

            GameViewModeResponse response = new GameViewModeUseCase(port).Execute(ListRequest());

            Assert.That(response.Success, Is.False);
            Assert.That(response.AvailableDevices, Is.Null);
            Assert.That(port.CountCalls("LoadSimulatorDeviceNames"), Is.Zero);
        }

        [Test]
        public void Execute_ListDevicesWithGameViewTargetWhenSimulatorIsUnavailable_FailsWithoutOpening()
        {
            // Verifies asking for the device list fails up front even when the view request alone
            // would have succeeded, so no view is opened for a request that cannot be completed.
            FakeGameViewSwitchPort port = new() { Kind = PlayModeViewKind.None, SimulatorAvailable = false };

            GameViewModeResponse response =
                new GameViewModeUseCase(port).Execute(new GameViewModeSchema { To = GameViewModeTarget.GameView, ListDevices = true });

            Assert.That(response.Success, Is.False);
            Assert.That(response.View, Is.EqualTo("None"));
            Assert.That(port.CountCalls("OpenView"), Is.Zero);
            Assert.That(port.CountCalls("LoadSimulatorDeviceNames"), Is.Zero);
        }

        [Test]
        public void Execute_ListDevicesWithDevice_ReadsTheListOnce()
        {
            // Verifies --device and --list-devices together read the device list a single time.
            FakeGameViewSwitchPort port = new();

            GameViewModeResponse response =
                new GameViewModeUseCase(port).Execute(new GameViewModeSchema { Device = "iPhone 12", ListDevices = true });

            Assert.That(response.Success, Is.True);
            Assert.That(response.Device, Is.EqualTo("Apple iPhone 12"));
            Assert.That(response.AvailableDevices, Is.EqualTo(port.DeviceNames.ToArray()));
            Assert.That(port.CountCalls("LoadSimulatorDeviceNames"), Is.EqualTo(1));
        }

        [Test]
        public void Execute_NoneFromGameView_ClosesTheViewEvenWithoutAGraphicsDevice()
        {
            // Verifies --to None closes the open view, which needs no graphics device, and reports no view after it.
            FakeGameViewSwitchPort port = new() { Kind = PlayModeViewKind.GameView, ViewsShowable = false };

            GameViewModeResponse response = new GameViewModeUseCase(port).Execute(Request(GameViewModeTarget.None));

            Assert.That(port.CountCalls("CloseMainView"), Is.EqualTo(1));
            Assert.That(response.Success, Is.True);
            Assert.That(response.Changed, Is.True);
            Assert.That(response.PreviousView, Is.EqualTo("GameView"));
            Assert.That(response.View, Is.EqualTo("None"));
            Assert.That(JObject.FromObject(response)["RenderWidth"], Is.Null);
        }

        [Test]
        public void Execute_NoneWhenNoViewIsOpen_ChangesNothing()
        {
            // Verifies --to None with no view open closes nothing.
            FakeGameViewSwitchPort port = new() { Kind = PlayModeViewKind.None };

            GameViewModeResponse response = new GameViewModeUseCase(port).Execute(Request(GameViewModeTarget.None));

            Assert.That(port.CountCalls("CloseMainView"), Is.Zero);
            Assert.That(response.Success, Is.True);
            Assert.That(response.Changed, Is.False);
        }

        [Test]
        public void Execute_DeviceWithNoneTarget_IsRejectedBeforeTouchingTheView()
        {
            // Verifies --device cannot be combined with --to None, since there is no Simulator to show it in.
            FakeGameViewSwitchPort port = new() { Kind = PlayModeViewKind.Simulator };

            GameViewModeResponse response = new GameViewModeUseCase(port).Execute(DeviceRequest(GameViewModeTarget.None, "iPhone 12"));

            Assert.That(response.Success, Is.False);
            Assert.That(port.CountCalls("CloseMainView"), Is.Zero);
            Assert.That(port.CountCalls("LoadSimulatorDeviceNames"), Is.Zero);
        }

        [Test]
        public void Execute_ReportOnSimulator_IncludesTheRenderSizeAndDpi()
        {
            // Verifies the Simulator report carries the size it renders at and the device dpi, which decide scaling.
            FakeGameViewSwitchPort port = new() { Kind = PlayModeViewKind.Simulator, TargetSize = new Vector2(2532f, 1170f), Dpi = 460f };

            GameViewModeResponse response = new GameViewModeUseCase(port).Execute(Request(null));

            Assert.That(response.RenderWidth, Is.EqualTo(2532));
            Assert.That(response.RenderHeight, Is.EqualTo(1170));
            Assert.That(response.SimulatorDpi, Is.EqualTo(460f));
        }

        [Test]
        public void Execute_SwapToSimulator_LeavesOutTheSizeAndSaysToAskAgain()
        {
            // Verifies a request that changed the view reports no render size, since Unity lays out the new size
            // only after the request, and that the message says to ask again; the dpi is already the new device's.
            FakeGameViewSwitchPort port = new() { Kind = PlayModeViewKind.GameView, TargetSize = LandscapeSize, Dpi = 326f };

            GameViewModeResponse response = new GameViewModeUseCase(port).Execute(Request(GameViewModeTarget.Simulator));

            Assert.That(JObject.FromObject(response)["RenderWidth"], Is.Null);
            Assert.That(JObject.FromObject(response)["RenderHeight"], Is.Null);
            Assert.That(response.SimulatorDpi, Is.EqualTo(326f));
            Assert.That(response.Message, Does.Contain("Run game-view-mode again for RenderWidth and RenderHeight"));
        }

        [Test]
        public void Execute_DeviceChangeOnOpenSimulator_LeavesOutTheStaleSize()
        {
            // Verifies switching the device in an open Simulator does not report the previous device's size.
            FakeGameViewSwitchPort port = new()
            {
                Kind = PlayModeViewKind.Simulator,
                TargetSize = new Vector2(1170f, 2532f),
                CurrentDevice = "Apple iPhone 12",
                Dpi = 440f,
            };

            GameViewModeResponse response = new GameViewModeUseCase(port).Execute(DeviceRequest(null, "Google Pixel 5"));

            Assert.That(response.Changed, Is.True);
            Assert.That(JObject.FromObject(response)["RenderWidth"], Is.Null);
            Assert.That(response.SimulatorDpi, Is.EqualTo(440f));
        }

        [Test]
        public void Execute_ReportWithoutLayout_LeavesOutTheSize()
        {
            // Verifies a view that has no size yet reports no render size instead of 0x0.
            FakeGameViewSwitchPort port = new() { Kind = PlayModeViewKind.GameView, TargetSize = Vector2.zero };

            JObject response = JObject.FromObject(new GameViewModeUseCase(port).Execute(Request(null)));

            Assert.That(response["RenderWidth"], Is.Null);
            Assert.That(response["RenderHeight"], Is.Null);
        }

        [Test]
        public void Execute_ReportOnGameViewAndNone_LeavesOutDpiAndSizeWithoutAView()
        {
            // Verifies the Game view report has its size but no dpi, and a report without a view has neither.
            FakeGameViewSwitchPort gameView = new() { Kind = PlayModeViewKind.GameView, TargetSize = new Vector2(1280f, 720f), Dpi = 460f };
            FakeGameViewSwitchPort none = new() { Kind = PlayModeViewKind.None };

            JObject onGameView = JObject.FromObject(new GameViewModeUseCase(gameView).Execute(Request(null)));
            JObject onNone = JObject.FromObject(new GameViewModeUseCase(none).Execute(Request(null)));

            Assert.That((int)onGameView["RenderWidth"], Is.EqualTo(1280));
            Assert.That(onGameView["SimulatorDpi"], Is.Null);
            Assert.That(onNone["RenderWidth"], Is.Null);
            Assert.That(onNone["SimulatorDpi"], Is.Null);
        }

        private sealed class FakeGameViewSwitchPort : IGameViewSwitchPort
        {
            public PlayModeViewKind Kind { get; set; } = PlayModeViewKind.GameView;
            public bool SimulatorAvailable { get; set; } = true;
            public bool ViewsShowable { get; set; } = true;
            public Vector2 TargetSize { get; set; } = LandscapeSize;
            public OrientationPolicy Policy { get; set; } = EverythingAllowed();
            public bool RotationApplies { get; set; } = true;
            public string Rendered { get; set; } = "Portrait";
            public string RenderedOverride { get; set; }
            public Exception SwapException { get; set; }
            public List<string> DeviceNames { get; } = new() { "Apple iPhone 12", "Apple iPhone 12 Pro", "Google Pixel 5" };
            public string CurrentDevice { get; set; } = "Google Pixel 5";
            public float? Dpi { get; set; }
            public Vector2? SizeAfterSwap { get; set; }
            public List<string> Calls { get; } = new();

            public int CountCalls(string prefix)
            {
                return Calls.Count(call => call.StartsWith(prefix, StringComparison.Ordinal));
            }

            public int IndexOfCall(string name)
            {
                return Calls.IndexOf(name);
            }

            public PlayModeViewKind GetMainViewKind()
            {
                Calls.Add("GetMainViewKind");
                return Kind;
            }

            public bool IsSimulatorAvailable()
            {
                Calls.Add("IsSimulatorAvailable");
                return SimulatorAvailable;
            }

            public bool CanShowViews()
            {
                Calls.Add("CanShowViews");
                return ViewsShowable;
            }

            public Vector2 GetMainViewTargetSize()
            {
                Calls.Add("GetMainViewTargetSize");
                return TargetSize;
            }

            public void SwapMainViewTo(PlayModeViewKind target)
            {
                Calls.Add("SwapMainViewTo:" + target);
                if (SwapException != null)
                {
                    throw SwapException;
                }

                Kind = target;
                if (SizeAfterSwap.HasValue)
                {
                    TargetSize = SizeAfterSwap.Value;
                }
            }

            public void CloseMainView()
            {
                Calls.Add("CloseMainView");
                Kind = PlayModeViewKind.None;
            }

            public float? GetSimulatorDpi()
            {
                Calls.Add("GetSimulatorDpi");
                return Dpi;
            }

            public void OpenView(PlayModeViewKind target)
            {
                Calls.Add("OpenView:" + target);
                Kind = target;
            }

            public OrientationPolicy ReadOrientationPolicy()
            {
                Calls.Add("ReadOrientationPolicy");
                return Policy;
            }

            // Mirrors the real bridge: a successful rotation is visible in the rendered orientation.
            public bool TrySetSimulatorRotation(int degrees)
            {
                Calls.Add("TrySetSimulatorRotation:" + degrees);
                if (!RotationApplies)
                {
                    return false;
                }

                Rendered = OrientationFor(degrees);
                return true;
            }

            public string GetSimulatorRenderedOrientation()
            {
                Calls.Add("GetSimulatorRenderedOrientation");
                return RenderedOverride ?? Rendered;
            }

            public IReadOnlyList<string> LoadSimulatorDeviceNames()
            {
                Calls.Add("LoadSimulatorDeviceNames");
                return DeviceNames;
            }

            public string GetSimulatorDeviceName()
            {
                Calls.Add("GetSimulatorDeviceName");
                return CurrentDevice;
            }

            public void SetSimulatorDevice(string friendlyName)
            {
                Calls.Add("SetSimulatorDevice:" + friendlyName);
                CurrentDevice = friendlyName;
            }

            private static string OrientationFor(int degrees)
            {
                switch (degrees)
                {
                    case 0:
                        return "Portrait";
                    case 90:
                        return "LandscapeRight";
                    case 180:
                        return "PortraitUpsideDown";
                    case 270:
                        return "LandscapeLeft";
                    default:
                        throw new ArgumentOutOfRangeException(nameof(degrees), degrees, "Unexpected rotation");
                }
            }
        }
    }
}
