FROM scratch
COPY --chown=65532:65532 data/ /data/
COPY ca-certificates.crt /etc/ssl/certs/ca-certificates.crt
COPY public.pem /public.pem
COPY mirror /mirror
USER 65532:65532
EXPOSE 17845
ENTRYPOINT ["/mirror"]
