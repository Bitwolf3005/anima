namespace Anima.C2E.Life.Faculties{
    /// <summary>MusicFaculty: its Update is an empty function (@004637B0).</summary>
    public sealed class MusicFaculty : IFaculty
    {
        public bool Active = true;
        bool IFaculty.Active { get => Active; set => Active = value; }
        void IFaculty.Update(Creature c) { }
    }
}
