/* Original Simple Joystick API, copyright Chris Seto 2010, Apache 2.0.
 * Extended for independently owned multi-device DirectInput sessions.
 */
using System;
using System.Collections.Generic;
using System.Linq;
using SlimDX.DirectInput;

namespace ETS2_Local_Radio_server
{
    internal sealed class DirectInputControllerProvider:IControllerProvider
    {
        private readonly DirectInput input=new DirectInput();
        private readonly IntPtr window;
        internal DirectInputControllerProvider(IntPtr handle){window=handle;}
        public IList<ControllerDevice> Enumerate()
        {
            return input.GetDevices(DeviceClass.GameController,DeviceEnumerationFlags.AttachedOnly).Select(d=>new ControllerDevice
            {Id="di:"+d.InstanceGuid.ToString("N"),Name=d.InstanceName,Product=d.ProductGuid.ToString("N"),Connected=true,Available=true}).ToList();
        }
        public IControllerHandle Open(ControllerDevice device)
        {
            var joystick=new Joystick(input,Guid.Parse(device.Id.Substring(3)));
            try
            {
                joystick.SetCooperativeLevel(window,CooperativeLevel.Background|CooperativeLevel.Nonexclusive);
                return new DirectInputHandle(joystick,device.Id);
            }
            catch{joystick.Dispose();throw;}
        }
        public void Dispose(){input.Dispose();}
        private sealed class DirectInputHandle:IControllerHandle
        {
            private Joystick joystick;private readonly string id;
            internal DirectInputHandle(Joystick device,string identity){joystick=device;id=identity;}
            public ControllerSample Read()
            {
                if(joystick.Acquire().IsFailure || joystick.Poll().IsFailure)throw new InvalidOperationException("DirectInput acquisition/poll failed");
                var state=joystick.GetCurrentState();
                return ControllerSample.Create(id,state.GetButtons(),state.GetPointOfViewControllers());
            }
            public void Dispose(){if(joystick==null)return;try{joystick.Unacquire();}finally{joystick.Dispose();joystick=null;}}
        }
    }
}
