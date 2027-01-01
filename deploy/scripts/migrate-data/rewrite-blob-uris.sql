-- PaymentFiles.BlobUri holds full addresses, which on kind point at Azurite.
-- Points them at the new account. Safe to run again.
--
-- sqlcmd ... -v BlobBase="https://<account>.blob.core.windows.net" -i rewrite-blob-uris.sql
SET NOCOUNT ON;
SET XACT_ABORT ON;

UPDATE PaymentFiles
SET BlobUri = '$(BlobBase)' + SUBSTRING(BlobUri, CHARINDEX('/payment-files/', BlobUri), LEN(BlobUri))
WHERE BlobUri LIKE '%/payment-files/%'
  AND BlobUri NOT LIKE '$(BlobBase)/payment-files/%';

PRINT CONCAT(@@ROWCOUNT, ' addresses rewritten.');

SELECT COUNT(*) AS NotRewritten
FROM PaymentFiles
WHERE BlobUri NOT LIKE '$(BlobBase)/payment-files/%';
