namespace Anima.C2E.Life{
    /// <summary>Where a receptor, emitter or neuroemitter points: a <see cref="Locus"/>, or one
    /// state of a neuron (brain loci).</summary>
    public readonly struct LocusRef
    {
        readonly Locus? _box;
        readonly float[]? _array;
        readonly int _index;

        public LocusRef(Locus box) { _box = box; _array = null; _index = 0; }
        public LocusRef(float[] array, int index) { _box = null; _array = array; _index = index; }

        public bool IsNull => _box == null && _array == null;

        public float Value
        {
            get => _box != null ? _box.Value : _array![_index];
            set { if (_box != null) _box.Value = value; else _array![_index] = value; }
        }

        public Locus? Box => _box;
        public float[]? Array => _array;
        public int Index => _index;

        public bool SameAs(LocusRef o) =>
            ReferenceEquals(_box, o._box) && ReferenceEquals(_array, o._array) && _index == o._index;

        public static implicit operator LocusRef(Locus l) => new LocusRef(l);
    }
}
