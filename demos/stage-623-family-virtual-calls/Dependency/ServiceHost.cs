namespace FamilyVirtualBases
{
    // System.ComponentModel.Component's shape: a protected virtual in its own assembly.
    public class ServiceHost
    {
        protected virtual object GetService(System.Type service) => service == typeof(int) ? (object)7 : null;
        protected virtual int Weight(int scale) => scale + 1;
    }
}
