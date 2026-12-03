# Stage 308 · Proven closed interface casts

An original IL castclass can use the managed stack's existing assignability proof for a closed interface. A class that already implements the exact interface preserves its reference identity through the cast. Bases, derived classes and null use the ordinary CLI rules.

The verification cases compare Windows x86 CLR, Node and Edge. The generic-argument mismatch and the widened object case use the run-time interface test of decision 0159: the mismatch throws `InvalidCastException`, which the kernel catches, and the widened source keeps its identity.
